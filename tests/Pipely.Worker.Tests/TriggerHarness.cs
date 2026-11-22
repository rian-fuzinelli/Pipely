extern alias worker;

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Domain.Executions;
using Pipely.Domain.Flows;
using Pipely.Infrastructure;
using Pipely.Infrastructure.Persistence;
using Quartz;

namespace Pipely.Worker.Tests;

/// <summary>Real persistence, Quartz and ExecutionStarter; the broker is replaced by a recorder.</summary>
internal sealed class TriggerHarness : IAsyncDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"pipely-worker-{Guid.NewGuid():N}.db");

    public TriggerHarness(Action<IServiceCollection>? configure = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Pipely"] = $"Data Source={_dbPath};Pooling=False;Default Timeout=5" })
            .Build();

        var services = new ServiceCollection()
            .AddLogging(b => b.SetMinimumLevel(LogLevel.Warning))
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IExecutionDispatcher>(Dispatcher)
            .AddScoped<ExecutionStarter>()
            .AddPipelyPersistence(configuration);
        services.AddQuartz();
        configure?.Invoke(services);
        Services = services.BuildServiceProvider();
    }

    public ServiceProvider Services { get; }

    public RecordingDispatcher Dispatcher { get; } = new();

    public async Task InitializeAsync()
    {
        await Services.MigratePipelyDatabaseAsync();
        await (await Services.GetRequiredService<ISchedulerFactory>().GetScheduler()).Start();
    }

    public async Task<Guid> CreateFlowAsync(string triggerType, object parameters, bool active = true)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PipelyDbContext>();
        var now = DateTimeOffset.UtcNow;
        var flow = Flow.Create($"flow-{Guid.NewGuid():N}", Guid.NewGuid(), now);
        var definition = new
        {
            nodes = new[] { new { id = "t", type = triggerType, name = "Trigger", typeVersion = 1, position = new { x = 0, y = 0 }, parameters } },
            edges = Array.Empty<object>(),
        };
        flow.SaveDraft(JsonSerializer.Serialize(definition, JsonSerializerOptions.Web), now);
        var version = flow.Publish(1, Guid.NewGuid(), now);
        if (active)
        {
            flow.Activate(now);
        }

        db.AddRange(flow, version);
        await db.SaveChangesAsync();
        return flow.Id;
    }

    public async Task SetActiveAsync(Guid flowId, bool active)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PipelyDbContext>();
        var flow = await db.Flows.SingleAsync(f => f.Id == flowId);
        if (active)
        {
            flow.Activate(DateTimeOffset.UtcNow);
        }
        else
        {
            flow.Deactivate(DateTimeOffset.UtcNow);
        }

        await db.SaveChangesAsync();
    }

    public async Task<List<Execution>> ExecutionsAsync(Guid flowId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PipelyDbContext>().Executions.AsNoTracking().Where(e => e.FlowId == flowId).ToListAsync();
    }

    public async Task<string?> TriggerErrorAsync(Guid flowId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PipelyDbContext>().Flows.AsNoTracking()
            .Where(f => f.Id == flowId).Select(f => f.TriggerError).SingleAsync();
    }

    public async Task AddRunningExecutionAsync(Guid flowId)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PipelyDbContext>();
        var flow = await db.Flows.SingleAsync(f => f.Id == flowId);
        var execution = Execution.Queue(flowId, flow.CurrentVersionId!.Value, TriggerKind.Cron, DateTimeOffset.UtcNow);
        execution.Start(DateTimeOffset.UtcNow);
        db.Executions.Add(execution);
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await (await Services.GetRequiredService<ISchedulerFactory>().GetScheduler()).Shutdown(waitForJobsToComplete: true);
        await Services.DisposeAsync();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(_dbPath + suffix);
        }
    }
}

internal sealed class RecordingDispatcher : IExecutionDispatcher
{
    private readonly List<Guid> _enqueued = [];

    public IReadOnlyList<Guid> Enqueued
    {
        get
        {
            lock (_enqueued)
            {
                return [.. _enqueued];
            }
        }
    }

    public Task EnqueueAsync(ExecutionRequested message, CancellationToken cancellationToken = default)
    {
        lock (_enqueued)
        {
            _enqueued.Add(message.ExecutionId);
        }

        return Task.CompletedTask;
    }

    public Task CancelAsync(CancelExecution message, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
