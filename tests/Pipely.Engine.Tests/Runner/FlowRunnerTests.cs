using System.Text.Json.Nodes;
using Pipely.Application.Executions;
using Pipely.Domain.Executions;
using static Pipely.Engine.Tests.Runner.RunnerHarness;

namespace Pipely.Engine.Tests.Runner;

public sealed class FlowRunnerTests : IAsyncDisposable
{
    private readonly RunnerHarness _h = new();

    [Fact]
    public async Task LinearFlow_PassesItemsAndResolvesExpressions()
    {
        var id = await _h.QueueAsync(
            [
                Node("t", "trigger.test"),
                Node("a", "test.set", new { field = "double", value = "{{ $json.n * 2 }}" }),
                Node("b", "test.set", new { field = "from", value = "{{ $node['a'].json.double }}-{{ $json.n }}" }),
            ],
            [Edge("t", "a"), Edge("a", "b")],
            """[{"n":1},{"n":5}]""");

        await _h.RunAsync(id);
        var (execution, runs, _) = await _h.LoadAsync(id);

        Assert.Equal(ExecutionStatus.Succeeded, execution.Status);
        Assert.Equal(["a", "b", "t"], runs.Select(r => r.NodeId).Order());
        var final = Output(runs.Single(r => r.NodeId == "b"));
        Assert.Equal(10, final[1]!["double"]!.GetValue<int>());
        Assert.Equal("2-5", final[1]!["from"]!.GetValue<string>());
    }

    [Fact]
    public async Task NodeExpressions_AcceptTheNodeIdOrItsName()
    {
        var named = new { id = "a", type = "test.set", name = "Doubler", typeVersion = 1, position = new { x = 0, y = 0 }, parameters = new { field = "double", value = "{{ $json.n * 2 }}" } };
        var id = await _h.QueueAsync(
            [
                Node("t", "trigger.test"),
                named,
                Node("b", "test.set", new { field = "both", value = "{{ $node['a'].json.double }}/{{ $node[\"Doubler\"].json.double }}" }),
            ],
            [Edge("t", "a"), Edge("a", "b")],
            """[{"n":3}]""");

        await _h.RunAsync(id);
        var (_, runs, _) = await _h.LoadAsync(id);

        Assert.Equal("6/6", Output(runs.Single(r => r.NodeId == "b"))[0]!["both"]!.GetValue<string>());
    }

    [Fact]
    public async Task If_RoutesItemsByPort_AndBranchWithoutItemsIsSkipped()
    {
        var id = await _h.QueueAsync(
            [
                Node("t", "trigger.test"),
                Node("if", "test.if", new { condition = "{{ $json.n > 2 }}" }),
                Node("big", "test.set", new { field = "big", value = true }),
                Node("small", "test.set", new { field = "small", value = true }),
            ],
            [Edge("t", "if"), Edge("if", "big", "true"), Edge("if", "small", "false")],
            """[{"n":5},{"n":9}]""");

        await _h.RunAsync(id);
        var (execution, runs, _) = await _h.LoadAsync(id);

        Assert.Equal(ExecutionStatus.Succeeded, execution.Status);
        Assert.DoesNotContain(runs, r => r.NodeId == "small");
        Assert.Equal(2, Output(runs.Single(r => r.NodeId == "big")).Count);
    }

    [Fact]
    public async Task EmptyOutput_StopsDownstream_ButSucceeds()
    {
        var id = await _h.QueueAsync(
            [Node("t", "trigger.test"), Node("e", "test.empty"), Node("after", "test.set", new { field = "x", value = 1 })],
            [Edge("t", "e"), Edge("e", "after")]);

        await _h.RunAsync(id);
        var (execution, runs, _) = await _h.LoadAsync(id);

        Assert.Equal(ExecutionStatus.Succeeded, execution.Status);
        Assert.DoesNotContain(runs, r => r.NodeId == "after");
    }

    [Fact]
    public async Task Retry_RecoversWithExponentialBackoff()
    {
        _h.Budget.Remaining = 2;
        var id = await _h.QueueAsync(
            [Node("t", "trigger.test"), Node("f", "test.flaky", retry: new { maxAttempts = 3, backoffMs = 1000 })],
            [Edge("t", "f")]);

        await _h.RunAdvancingClockAsync(id, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        var (execution, runs, _) = await _h.LoadAsync(id);
        var attempts = runs.Where(r => r.NodeId == "f").ToList();

        Assert.Equal(ExecutionStatus.Succeeded, execution.Status);
        Assert.Equal([NodeRunStatus.Failed, NodeRunStatus.Failed, NodeRunStatus.Succeeded], attempts.Select(a => a.Status));
        Assert.Equal([1, 2, 3], attempts.Select(a => a.Attempt));
        AssertGap(attempts[0], attempts[1], TimeSpan.FromSeconds(1));
        AssertGap(attempts[1], attempts[2], TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Retry_Exhausted_FailsExecution()
    {
        _h.Budget.Remaining = 10;
        var id = await _h.QueueAsync(
            [Node("t", "trigger.test"), Node("f", "test.flaky", retry: new { maxAttempts = 1, backoffMs = 0 }), Node("after", "test.empty")],
            [Edge("t", "f"), Edge("f", "after")]);

        await _h.RunAsync(id);
        var (execution, runs, logs) = await _h.LoadAsync(id);

        Assert.Equal(ExecutionStatus.Failed, execution.Status);
        Assert.Equal("Node 'f' failed: boom", execution.Error);
        Assert.Equal(2, _h.Budget.Calls);
        Assert.DoesNotContain(runs, r => r.NodeId == "after");
        Assert.Contains(logs, l => l.NodeId == "f" && l.Level == LogSeverity.Error);
    }

    [Fact]
    public async Task RetryExecution_ResumesFromFailedNode_WithoutRerunningSucceededNodes()
    {
        _h.Budget.Remaining = 1;
        var nodes = new[] { Node("t", "trigger.test"), Node("a", "test.set", new { field = "x", value = 1 }), Node("f", "test.flaky") };
        var first = await _h.QueueAsync(nodes, [Edge("t", "a"), Edge("a", "f")]);
        await _h.RunAsync(first);

        var retry = await _h.QueueAsync([], [], parent: first, versionId: await _h.VersionOfAsync(first));
        await _h.RunAsync(retry);
        var (execution, runs, _) = await _h.LoadAsync(retry);

        Assert.Equal(ExecutionStatus.Succeeded, execution.Status);
        Assert.Equal(["f"], runs.Select(r => r.NodeId)); // t and a reused from the failed execution
        Assert.Equal(1, Output(runs[0])[0]!["x"]!.GetValue<int>());
    }

    [Fact]
    public async Task Redelivery_OfFinishedExecution_IsIgnored()
    {
        var id = await _h.QueueAsync([Node("t", "trigger.test")], []);
        await _h.RunAsync(id);

        await _h.RunAsync(id);
        var (_, runs, _) = await _h.LoadAsync(id);

        Assert.Single(runs);
    }

    [Fact]
    public async Task NodeTimeout_FailsTheNode()
    {
        var id = await _h.QueueAsync([Node("t", "trigger.test"), Node("h", "test.hang", timeoutMs: 1000)], [Edge("t", "h")]);

        await _h.RunAdvancingClockAsync(id, TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken);
        var (execution, _, _) = await _h.LoadAsync(id);

        Assert.Equal(ExecutionStatus.Failed, execution.Status);
        Assert.Contains("Timed out", execution.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecutionTimeout_FailsTheExecution()
    {
        _h.RunnerOptions.ExecutionTimeout = TimeSpan.FromSeconds(2);
        var id = await _h.QueueAsync([Node("t", "trigger.test"), Node("h", "test.hang")], [Edge("t", "h")]);

        var run = _h.RunAsync(id);
        await WaitForAsync(() => _h.Events.All.Any(e => e is { NodeId: "h", Status: "Running" }));
        _h.Clock.Advance(TimeSpan.FromSeconds(3));
        await run;
        var (execution, runs, _) = await _h.LoadAsync(id);

        Assert.Equal(ExecutionStatus.Failed, execution.Status);
        Assert.Contains("Execution timed out", execution.Error, StringComparison.Ordinal);
        Assert.Equal(NodeRunStatus.Canceled, runs.Single(r => r.NodeId == "h").Status);
    }

    [Fact]
    public async Task Cancel_StopsRunningNode_AndMarksCanceled()
    {
        var id = await _h.QueueAsync([Node("t", "trigger.test"), Node("h", "test.hang")], [Edge("t", "h")]);
        using var cts = new CancellationTokenSource();

        var run = _h.RunCancellableAsync(id, cts.Token);
        while (!_h.Events.All.Any(e => e is { NodeId: "h", Status: "Running" }))
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        await cts.CancelAsync();
        await run;
        var (execution, runs, _) = await _h.LoadAsync(id);

        Assert.Equal(ExecutionStatus.Canceled, execution.Status);
        Assert.Equal(NodeRunStatus.Canceled, runs.Single(r => r.NodeId == "h").Status);
    }

    [Fact]
    public async Task CredentialValues_AreMaskedInLogsAndErrors()
    {
        var credentialId = Guid.NewGuid();
        _h.Vault.Credentials[credentialId] = new JsonObject { ["token"] = "s3cr3t-token-value" };
        var id = await _h.QueueAsync([Node("t", "trigger.test"), Node("l", "test.leak", credentialId: credentialId)], [Edge("t", "l")]);

        await _h.RunAsync(id);
        var (execution, runs, logs) = await _h.LoadAsync(id);

        Assert.DoesNotContain("s3cr3t", execution.Error!, StringComparison.Ordinal);
        Assert.All(logs, l => Assert.DoesNotContain("s3cr3t", l.Message, StringComparison.Ordinal));
        Assert.All(runs, r => Assert.DoesNotContain("s3cr3t", r.Error ?? string.Empty, StringComparison.Ordinal));
        Assert.All(_h.Events.All, e => Assert.DoesNotContain("s3cr3t", e.Message ?? string.Empty, StringComparison.Ordinal));
        Assert.Contains(logs, l => l.Message.Contains("***", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Events_ReportExecutionAndNodeLifecycle()
    {
        var id = await _h.QueueAsync([Node("t", "trigger.test")], []);

        await _h.RunAsync(id);

        var statuses = _h.Events.All.Where(e => e.Kind == ExecutionEventKind.Execution).Select(e => e.Status);
        Assert.Equal(["Running", "Succeeded"], statuses);
        Assert.Contains(_h.Events.All, e => e is { Kind: ExecutionEventKind.Node, NodeId: "t", Status: "Succeeded" });
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        while (!condition())
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    private static void AssertGap(NodeRun earlier, NodeRun later, TimeSpan backoff)
    {
        var gap = later.StartedAt - earlier.FinishedAt!.Value;
        Assert.InRange(gap, backoff, backoff + TimeSpan.FromMilliseconds(300));
    }

    public ValueTask DisposeAsync() => _h.DisposeAsync();
}
