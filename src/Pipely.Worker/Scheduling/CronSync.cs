using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Application.Flows;
using Pipely.Domain.Executions;
using Pipely.Infrastructure.Scheduling;
using Quartz;

namespace Pipely.Worker.Scheduling;

public sealed class TriggerSyncOptions
{
    public const string Section = "Triggers";

    /// <summary>How often schedules and folder watchers are reconciled with the active flows.</summary>
    public TimeSpan SyncInterval { get; set; } = TimeSpan.FromSeconds(15);
}

/// <summary>
/// Keeps one Quartz job per active flow whose trigger is <c>trigger.cron</c>. The database is the source of truth:
/// publishing, activating or deactivating a flow in the API is picked up on the next sync, so Quartz runs on an
/// in-memory store and is rebuilt from the flows on every start.
/// </summary>
public sealed partial class CronSync(
    ISchedulerFactory schedulers,
    IServiceScopeFactory scopes,
    IOptions<TriggerSyncOptions> options,
    ILogger<CronSync> logger) : BackgroundService
{
    public const string TriggerType = "trigger.cron";
    private const string Group = "cron";
    private readonly Dictionary<Guid, string> _scheduled = [];
    private readonly SemaphoreSlim _gate = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.SyncInterval);
        do
        {
            try
            {
                await SyncOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogSyncFailed(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Schedules new or changed cron flows and unschedules the rest. Returns the scheduled flow ids.</summary>
    public async Task<IReadOnlyCollection<Guid>> SyncOnceAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var scheduler = await schedulers.GetScheduler(ct);
            List<ActiveTrigger> active;
            await using (var scope = scopes.CreateAsyncScope())
            {
                active = await TriggerLookup.FindAsync(scope.ServiceProvider.GetRequiredService<IPipelyDbContext>(), TriggerType, ct);
            }

            var desired = new Dictionary<Guid, (string Signature, CronExpression Expression)>();
            foreach (var flow in active)
            {
                if (CronSchedule.TryParse(flow.Parameters.Optional("cron"), flow.Parameters.Optional("timeZone"), out var expression, out var error))
                {
                    desired[flow.FlowId] = ($"{flow.FlowVersionId}|{expression}|{expression!.TimeZone.Id}", expression);
                }
                else
                {
                    LogInvalidCron(flow.FlowName, error!);
                }
            }

            foreach (var flowId in _scheduled.Keys.Where(id => !desired.ContainsKey(id)).ToList())
            {
                await scheduler.DeleteJob(new JobKey(flowId.ToString(), Group), ct);
                _scheduled.Remove(flowId);
            }

            foreach (var (flowId, (signature, expression)) in desired)
            {
                if (_scheduled.TryGetValue(flowId, out var current) && current == signature)
                {
                    continue;
                }

                var job = JobBuilder.Create<CronFireJob>()
                    .WithIdentity(flowId.ToString(), Group)
                    .UsingJobData(CronFireJob.FlowIdKey, flowId.ToString())
                    .Build();
                var trigger = TriggerBuilder.Create()
                    .WithIdentity(flowId.ToString(), Group)
                    .WithSchedule(CronScheduleBuilder.Create(expression).WithMisfireInstruction(CronTriggerMisfireInstruction.DoNothing))
                    .Build();

                await scheduler.ScheduleJob(job, [trigger], new ScheduleJobOptions { Replace = true }, ct);
                _scheduled[flowId] = signature;
            }

            return _scheduled.Keys.ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public override void Dispose()
    {
        _gate.Dispose();
        base.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Flow '{Flow}' has an invalid schedule: {Error}")]
    private partial void LogInvalidCron(string flow, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Schedule sync failed")]
    private partial void LogSyncFailed(Exception ex);
}

/// <summary>Fires one cron flow: starts an execution unless the overlap policy says to skip.</summary>
public sealed partial class CronFireJob(IServiceScopeFactory scopes, ILogger<CronFireJob> logger) : IJob
{
    public const string FlowIdKey = "flowId";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var flowId = Guid.Parse(context.MergedJobDataMap.GetString(FlowIdKey)!);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IPipelyDbContext>();

        // Re-read: the flow may have been deactivated or republished since the last sync.
        var flow = (await TriggerLookup.FindAsync(db, CronSync.TriggerType, cancellationToken)).FirstOrDefault(f => f.FlowId == flowId);
        if (flow is null)
        {
            return;
        }

        var skipIfBusy = !string.Equals(flow.Parameters.Optional("overlap"), "queue", StringComparison.OrdinalIgnoreCase);
        var firedAt = context.ScheduledFireTimeUtc ?? context.FireTimeUtc;
        var result = await scope.ServiceProvider.GetRequiredService<ExecutionStarter>().StartAsync(
            flow.FlowId, flow.FlowVersionId, TriggerKind.Cron, [new JsonObject { ["firedAt"] = firedAt.ToString("O") }], skipIfBusy, cancellationToken: cancellationToken);

        if (result.Outcome != StartOutcome.Queued)
        {
            LogNotStarted(flow.FlowName, result.Outcome);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Scheduled run of '{Flow}' not started: {Outcome}")]
    private partial void LogNotStarted(string flow, StartOutcome outcome);
}

internal static class JsonParams
{
    public static string? Optional(this JsonObject p, string name) => p[name]?.ToString();
}
