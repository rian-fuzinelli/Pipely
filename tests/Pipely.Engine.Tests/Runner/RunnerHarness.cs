using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Domain.Executions;
using Pipely.Domain.Flows;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Engine.Tests.Runner;

/// <summary>Real FlowRunner over an in-memory SQLite database, fake nodes and a controllable clock.</summary>
internal sealed class RunnerHarness : IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ServiceProvider _services;

    public RunnerHarness()
    {
        _connection.Open();
        var registry = new NodeRegistry();
        registry.RegisterAssembly(typeof(RunnerHarness).Assembly);

        _services = new ServiceCollection()
            .AddDbContext<PipelyDbContext>(o => o.UseSqlite(_connection))
            .AddScoped<IPipelyDbContext>(sp => sp.GetRequiredService<PipelyDbContext>())
            .AddSingleton(registry)
            .AddSingleton(Budget)
            .AddSingleton<TimeProvider>(Clock)
            .AddSingleton<ICredentialVault>(Vault)
            .AddSingleton<IExecutionEvents>(Events)
            .AddSingleton(Options.Create(RunnerOptions))
            .AddScoped<FlowRunner>()
            .BuildServiceProvider();

        using var scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<PipelyDbContext>().Database.Migrate();
    }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 21, 12, 0, 0, TimeSpan.Zero));
    public FailureBudget Budget { get; } = new();
    public FakeVault Vault { get; } = new();
    public RecordingEvents Events { get; } = new();
    public FlowRunnerOptions RunnerOptions { get; } = new();

    public static object Node(
        string id, string type, object? parameters = null, object? retry = null, int? timeoutMs = null, Guid? credentialId = null) =>
        new { id, type, name = id, typeVersion = 1, position = new { x = 0, y = 0 }, parameters, retry, timeoutMs, credentialId };

    public static object Edge(string from, string to, string fromPort = "main") => new { from, fromPort, to, toPort = "main" };

    public async Task<Guid> QueueAsync(object[] nodes, object[] edges, string triggerData = """[{"n":1}]""", Guid? parent = null, Guid? versionId = null)
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PipelyDbContext>();

        FlowVersion version;
        if (versionId is { } existing)
        {
            version = await db.FlowVersions.SingleAsync(v => v.Id == existing);
        }
        else
        {
            var flow = Flow.Create("f", Guid.NewGuid(), Clock.GetUtcNow());
            flow.SaveDraft(JsonSerializer.Serialize(new { nodes, edges }, JsonSerializerOptions.Web), Clock.GetUtcNow());
            version = flow.Publish(1, Guid.NewGuid(), Clock.GetUtcNow());
            db.AddRange(flow, version);
        }

        var execution = Execution.Queue(version.FlowId, version.Id, TriggerKind.Manual, Clock.GetUtcNow(), parent, triggerData);
        db.Executions.Add(execution);
        await db.SaveChangesAsync();
        return execution.Id;
    }

    public Task RunAsync(Guid executionId) => RunCancellableAsync(executionId, TestContext.Current.CancellationToken);

    public async Task RunCancellableAsync(Guid executionId, CancellationToken ct)
    {
        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FlowRunner>().RunAsync(executionId, ct);
    }

    /// <summary>Runs while advancing the fake clock, for retries/timeouts that wait on it.</summary>
    public async Task RunAdvancingClockAsync(Guid executionId, TimeSpan step, CancellationToken ct = default)
    {
        var run = Task.Run(() => RunCancellableAsync(executionId, ct), ct);
        while (!run.IsCompleted)
        {
            await Task.Delay(5, ct);
            Clock.Advance(step);
        }

        await run;
    }

    public async Task<(Execution Execution, List<NodeRun> Runs, List<LogEntry> Logs)> LoadAsync(Guid executionId)
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PipelyDbContext>();
        return (
            await db.Executions.AsNoTracking().SingleAsync(e => e.Id == executionId),
            (await db.NodeRuns.AsNoTracking().Where(r => r.ExecutionId == executionId).ToListAsync()).OrderBy(r => r.StartedAt).ThenBy(r => r.Attempt).ToList(),
            await db.LogEntries.AsNoTracking().Where(l => l.ExecutionId == executionId).ToListAsync());
    }

    public async Task<Guid> VersionOfAsync(Guid executionId)
    {
        await using var scope = _services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<PipelyDbContext>().Executions.FindAsync(executionId))!.FlowVersionId;
    }

    public static JsonArray Output(NodeRun run, string port = "main") => JsonNode.Parse(run.OutputJson!)![port]!.AsArray();

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }
}

internal sealed class FakeVault : ICredentialVault
{
    public Dictionary<Guid, JsonObject> Credentials { get; } = [];

    public Task<JsonObject?> GetAsync(Guid credentialId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Credentials.TryGetValue(credentialId, out var c) ? c.DeepClone().AsObject() : null);
}

internal sealed class RecordingEvents : IExecutionEvents
{
    private readonly List<ExecutionEvent> _events = [];

    public IReadOnlyList<ExecutionEvent> All
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    public Task PublishAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken = default)
    {
        lock (_events)
        {
            _events.Add(executionEvent);
        }

        return Task.CompletedTask;
    }
}
