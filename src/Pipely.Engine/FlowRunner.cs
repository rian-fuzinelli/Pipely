using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Domain.Executions;
using Pipely.Domain.Flows;
using Pipely.Engine.Expressions;
using Pipely.Sdk;

namespace Pipely.Engine;

/// <summary>
/// Runs one execution: walks the DAG in topological order, routes items between ports, retries and times out nodes,
/// and persists every attempt so a crashed or failed execution can resume from the node that did not finish.
/// </summary>
public sealed class FlowRunner(
    IPipelyDbContext db,
    NodeRegistry registry,
    IServiceProvider services,
    ICredentialVault vault,
    IExecutionEvents events,
    TimeProvider clock,
    IOptions<FlowRunnerOptions> options)
{
    private readonly FlowRunnerOptions _options = options.Value;

    public async Task RunAsync(Guid executionId, CancellationToken cancellationToken)
    {
        var execution = await db.Executions.SingleOrDefaultAsync(e => e.Id == executionId, cancellationToken);
        if (execution is null || execution.IsFinished)
        {
            return; // duplicate or stale delivery
        }

        var version = await db.FlowVersions.AsNoTracking().SingleAsync(v => v.Id == execution.FlowVersionId, cancellationToken);
        var definition = FlowDefinition.Parse(version.DefinitionJson);
        var order = definition.TopologicalOrder() ?? throw new InvalidOperationException("Published flow contains a cycle.");

        execution.Start(clock.GetUtcNow());
        await InterruptDanglingRunsAsync(execution.Id, cancellationToken);
        await SaveAsync(cancellationToken);
        await PublishAsync(execution, ExecutionEventKind.Execution, execution.Status.ToString(), cancellationToken: cancellationToken);

        // A plugin removed after publishing: fail clearly before running anything.
        if (definition.Nodes.FirstOrDefault(n => !registry.Contains(n.Type)) is { } unknown)
        {
            execution.Fail($"Unknown node type '{unknown.Type}' in node '{unknown.Name}' (missing plugin?).", clock.GetUtcNow());
            await FinishAsync(execution);
            return;
        }

        using var executionTimeout = new CancellationTokenSource(_options.ExecutionTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, executionTimeout.Token);

        var state = new RunState(execution, definition, await LoadCompletedOutputsAsync(execution, cancellationToken), new SecretMask());

        foreach (var node in order)
        {
            var outcome = await RunNodeAsync(state, node, linked.Token);
            if (outcome == NodeOutcome.Continue)
            {
                continue;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                execution.Cancel(clock.GetUtcNow());
            }
            else if (executionTimeout.IsCancellationRequested)
            {
                execution.Fail($"Execution timed out after {_options.ExecutionTimeout}.", clock.GetUtcNow());
            }
            else
            {
                execution.Fail(state.Mask.Apply(state.FailureMessage!), clock.GetUtcNow());
            }

            await FinishAsync(execution);
            return;
        }

        execution.Succeed(clock.GetUtcNow());
        await FinishAsync(execution);
    }

    private async Task<NodeOutcome> RunNodeAsync(RunState state, FlowNode node, CancellationToken ct)
    {
        var descriptor = registry.Get(node.Type);
        var input = descriptor.Metadata.IsTrigger ? ParseItems(state.Execution.TriggerDataJson) : CollectInput(state, node);
        if (input is null)
        {
            return NodeOutcome.Continue; // unreachable branch or upstream emitted no items: nothing to do
        }

        if (state.Completed.TryGetValue(node.Id, out var previous))
        {
            state.Outputs[node.Id] = previous; // resumed: already succeeded, never run twice
            return NodeOutcome.Continue;
        }

        if (ct.IsCancellationRequested)
        {
            return NodeOutcome.Stop;
        }

        // Bookkeeping uses CancellationToken.None: a cancel must still leave a consistent history behind.
        var maxAttempts = 1 + (node.Retry?.MaxAttempts ?? 0);
        var attemptOffset = await db.NodeRuns.CountAsync(r => r.ExecutionId == state.Execution.Id && r.NodeId == node.Id, CancellationToken.None);

        for (var attempt = 1; ; attempt++)
        {
            var run = NodeRun.Start(state.Execution.Id, node.Id, attemptOffset + attempt, Serialize(input), clock.GetUtcNow());
            db.NodeRuns.Add(run);
            await SaveAsync(CancellationToken.None);
            await PublishAsync(state.Execution, ExecutionEventKind.Node, run.Status.ToString(), node.Id, cancellationToken: CancellationToken.None);

            var logger = new NodeLogger(state.Execution.Id, node.Id, state.Mask, clock);
            var timeout = node.TimeoutMs is { } ms ? TimeSpan.FromMilliseconds(ms) : _options.DefaultNodeTimeout;
            using var nodeTimeout = new CancellationTokenSource(timeout, clock);
            using var nodeToken = CancellationTokenSource.CreateLinkedTokenSource(ct, nodeTimeout.Token);

            string? error;
            try
            {
                var context = BuildContext(state, node, input, logger);
                var executor = (INodeExecutor)ActivatorUtilities.CreateInstance(services, descriptor.ExecutorType);
                var result = await executor.ExecuteAsync(context, nodeToken.Token);

                state.Outputs[node.Id] = result.Outputs;
                run.Succeed(Serialize(result.Outputs), clock.GetUtcNow());
                await PersistAttemptAsync(state, node, run, logger);
                return NodeOutcome.Continue;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                run.Cancel(clock.GetUtcNow());
                await PersistAttemptAsync(state, node, run, logger);
                return NodeOutcome.Stop;
            }
            catch (OperationCanceledException) when (nodeTimeout.IsCancellationRequested)
            {
                error = $"Timed out after {timeout}.";
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                error = ex.Message;
            }

            error = state.Mask.Apply(error);
            logger.LogError(error);
            run.Fail(error, clock.GetUtcNow());
            await PersistAttemptAsync(state, node, run, logger);

            if (attempt >= maxAttempts)
            {
                state.FailureMessage = $"Node '{node.Name}' failed: {error}";
                return NodeOutcome.Stop;
            }

            var backoff = TimeSpan.FromMilliseconds((node.Retry?.BackoffMs ?? 0) * Math.Pow(2, attempt - 1));
            try
            {
                await Task.Delay(backoff, clock, ct);
            }
            catch (OperationCanceledException)
            {
                return NodeOutcome.Stop;
            }
        }
    }

    private NodeContext BuildContext(RunState state, FlowNode node, IReadOnlyList<JsonObject> input, NodeLogger logger)
    {
        var parameters = node.Parameters is { ValueKind: JsonValueKind.Object } p ? JsonNode.Parse(p.GetRawText())!.AsObject() : [];
        // $node['x'] accepts a node's id (stable, shown in the editor) or its display name.
        var byName = new Dictionary<string, JsonObject?>(StringComparer.Ordinal);
        var ran = state.Definition.Nodes.Where(n => state.Outputs.ContainsKey(n.Id)).ToList();
        foreach (var n in ran)
        {
            byName[n.Id] = FirstItem(state.Outputs[n.Id]);
        }

        foreach (var n in ran)
        {
            byName.TryAdd(n.Name, FirstItem(state.Outputs[n.Id]));
        }

        JsonObject Resolve(int index) =>
            ExpressionEvaluator.Resolve(parameters, new ExpressionScope(
                index < input.Count ? input[index] : null, byName, state.Execution.Id, clock.GetUtcNow()));

        async Task<JsonObject?> GetCredential(CancellationToken ct)
        {
            if (node.CredentialId is not { } credentialId)
            {
                return null;
            }

            var credential = await vault.GetAsync(credentialId, ct);
            foreach (var value in credential?.Select(kv => kv.Value).OfType<JsonValue>() ?? [])
            {
                state.Mask.Add(value.ToString());
            }

            return credential;
        }

        return new NodeContext(state.Execution.Id, node.Id, node.Name, input, Resolve, GetCredential, logger);
    }

    private async Task PersistAttemptAsync(RunState state, FlowNode node, NodeRun run, NodeLogger logger)
    {
        db.LogEntries.AddRange(logger.Entries);
        await SaveAsync(CancellationToken.None);
        await PublishAsync(state.Execution, ExecutionEventKind.Node, run.Status.ToString(), node.Id, run.Error, CancellationToken.None);
        foreach (var entry in logger.Entries)
        {
            await PublishAsync(state.Execution, ExecutionEventKind.Log, entry.Level.ToString(), node.Id, entry.Message, CancellationToken.None);
        }
    }

    private static IReadOnlyList<JsonObject>? CollectInput(RunState state, FlowNode node)
    {
        var incoming = state.Definition.Edges.Where(e => e.To == node.Id).ToList();
        var items = incoming
            .Where(e => state.Outputs.ContainsKey(e.From))
            .SelectMany(e => state.Outputs[e.From].TryGetValue(e.FromPort, out var port) ? port : [])
            .Select(i => i.DeepClone().AsObject())
            .ToList();

        return items.Count > 0 ? items : null;
    }

    /// <summary>Succeeded node outputs of this execution (redelivery) and of the failed execution it retries.</summary>
    private async Task<Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<JsonObject>>>> LoadCompletedOutputsAsync(
        Execution execution, CancellationToken ct)
    {
        var sources = new[] { execution.Id, execution.ParentExecutionId ?? execution.Id };
        var runs = await db.NodeRuns.AsNoTracking()
            .Where(r => sources.Contains(r.ExecutionId) && r.Status == NodeRunStatus.Succeeded)
            .ToListAsync(ct);

        return runs
            .OrderBy(r => r.ExecutionId == execution.Id) // this execution's own results win
            .GroupBy(r => r.NodeId)
            .ToDictionary(g => g.Key, g => DeserializeOutputs(g.Last().OutputJson!));
    }

    /// <summary>Attempts left Running by a crashed worker are closed so history stays truthful.</summary>
    private async Task InterruptDanglingRunsAsync(Guid executionId, CancellationToken ct)
    {
        var dangling = await db.NodeRuns.Where(r => r.ExecutionId == executionId && r.Status == NodeRunStatus.Running).ToListAsync(ct);
        foreach (var run in dangling)
        {
            run.Fail("Interrupted: the worker stopped during this attempt.", clock.GetUtcNow());
        }
    }

    private async Task FinishAsync(Execution execution)
    {
        await SaveAsync(CancellationToken.None);
        await PublishAsync(execution, ExecutionEventKind.Execution, execution.Status.ToString(), message: execution.Error, cancellationToken: CancellationToken.None);
    }

    private Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    private async Task PublishAsync(
        Execution execution, ExecutionEventKind kind, string status, string? nodeId = null, string? message = null, CancellationToken cancellationToken = default)
    {
        try
        {
            await events.PublishAsync(new ExecutionEvent(execution.Id, execution.FlowId, kind, status, clock.GetUtcNow(), nodeId, message), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Progress events are best effort; the database is the source of truth.
        }
    }

    private static JsonObject? FirstItem(IReadOnlyDictionary<string, IReadOnlyList<JsonObject>> outputs) =>
        outputs.Values.SelectMany(items => items).FirstOrDefault();

    private static IReadOnlyList<JsonObject> ParseItems(string json) =>
        JsonNode.Parse(json)?.AsArray().OfType<JsonObject>().Select(o => o.DeepClone().AsObject()).ToList() ?? [];

    private static string Serialize(IReadOnlyList<JsonObject> items) => new JsonArray([.. items.Select(i => i.DeepClone())]).ToJsonString();

    private static string Serialize(IReadOnlyDictionary<string, IReadOnlyList<JsonObject>> outputs)
    {
        var root = new JsonObject();
        foreach (var (port, items) in outputs)
        {
            root[port] = new JsonArray([.. items.Select(i => i.DeepClone())]);
        }

        return root.ToJsonString();
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<JsonObject>> DeserializeOutputs(string json) =>
        JsonNode.Parse(json)!.AsObject().ToDictionary(
            kv => kv.Key,
            kv => (IReadOnlyList<JsonObject>)kv.Value!.AsArray().OfType<JsonObject>().Select(o => o.DeepClone().AsObject()).ToList());

    private enum NodeOutcome
    {
        Continue,
        Stop,
    }

    private sealed class RunState(
        Execution execution,
        FlowDefinition definition,
        Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<JsonObject>>> completed,
        SecretMask mask)
    {
        public Execution Execution { get; } = execution;
        public FlowDefinition Definition { get; } = definition;
        public Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<JsonObject>>> Completed { get; } = completed;
        public Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<JsonObject>>> Outputs { get; } = [];
        public SecretMask Mask { get; } = mask;
        public string? FailureMessage { get; set; }
    }
}
