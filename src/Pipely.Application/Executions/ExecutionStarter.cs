using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Pipely.Application.Abstractions;
using Pipely.Domain.Executions;

namespace Pipely.Application.Executions;

public enum StartOutcome
{
    Queued,

    /// <summary>The execution was saved but the queue rejected it; it is marked Failed.</summary>
    QueueUnavailable,

    /// <summary>Overlap policy "skip": a previous execution of this flow is still queued or running.</summary>
    SkippedOverlap,
}

public sealed record StartResult(StartOutcome Outcome, Execution? Execution);

/// <summary>The one way executions are created, whatever fired them: button, schedule, folder or webhook.</summary>
public sealed class ExecutionStarter(IPipelyDbContext db, IExecutionDispatcher dispatcher, TimeProvider clock)
{
    public async Task<StartResult> StartAsync(
        Guid flowId,
        Guid flowVersionId,
        TriggerKind trigger,
        IReadOnlyList<JsonObject> items,
        bool skipIfBusy = false,
        Guid? parentExecutionId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (skipIfBusy && await db.Executions.AnyAsync(
                e => e.FlowId == flowId && (e.Status == ExecutionStatus.Queued || e.Status == ExecutionStatus.Running), cancellationToken))
        {
            return new StartResult(StartOutcome.SkippedOverlap, null);
        }

        var json = new JsonArray([.. items.Select(i => i.DeepClone())]).ToJsonString();
        var execution = Execution.Queue(flowId, flowVersionId, trigger, clock.GetUtcNow(), parentExecutionId, json);
        db.Executions.Add(execution);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            // The execution is already saved: a caller that disconnects now must not leave it Queued with no message,
            // which would also block every later run of a flow whose overlap policy is "skip".
            await dispatcher.EnqueueAsync(new ExecutionRequested(execution.Id), CancellationToken.None);
            return new StartResult(StartOutcome.Queued, execution);
        }
        catch (Exception)
        {
            execution.Fail("The execution queue is unavailable.", clock.GetUtcNow());
            await db.SaveChangesAsync(CancellationToken.None);
            return new StartResult(StartOutcome.QueueUnavailable, execution);
        }
    }
}
