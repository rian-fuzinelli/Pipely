using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pipely.Application.Settings;
using Pipely.Domain.Executions;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Worker.Tests;

public sealed class RetentionTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly TriggerHarness _h = new();

    public ValueTask InitializeAsync() => new(_h.InitializeAsync());

    [Fact]
    public async Task Purge_RemovesOnlyFinishedExecutionsOlderThanRetention_WithTheirRunsAndLogs()
    {
        var ct = TestContext.Current.CancellationToken;
        var flowId = await _h.CreateFlowAsync("trigger.manual", new { });
        await using var scope = _h.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PipelyDbContext>();
        var versionId = (await db.Flows.SingleAsync(f => f.Id == flowId, ct)).CurrentVersionId!.Value;

        Execution Finished(int daysAgo)
        {
            var e = Execution.Queue(flowId, versionId, TriggerKind.Manual, Now.AddDays(-daysAgo));
            e.Start(Now.AddDays(-daysAgo));
            e.Succeed(Now.AddDays(-daysAgo));
            return e;
        }

        var old = Finished(40);
        var recent = Finished(5);
        var stuck = Execution.Queue(flowId, versionId, TriggerKind.Manual, Now.AddDays(-90)); // still queued: never purged
        var run = NodeRun.Start(old.Id, "t", 1, "[]", Now.AddDays(-40));
        db.AddRange(old, recent, stuck, run, LogEntry.Create(old.Id, "t", LogSeverity.Information, "x", Now.AddDays(-40)));
        await db.SaveChangesAsync(ct);

        var removed = await RetentionSettings.PurgeAsync(db, Now, ct);

        Assert.Equal(1, removed);
        var left = await db.Executions.AsNoTracking().Select(e => e.Id).ToListAsync(ct);
        Assert.Equal(new[] { recent.Id, stuck.Id }.Order(), left.Order());
        Assert.False(await db.NodeRuns.AnyAsync(r => r.ExecutionId == old.Id, ct));
        Assert.False(await db.LogEntries.AnyAsync(l => l.ExecutionId == old.Id, ct));

        await RetentionSettings.SetDaysAsync(db, 3, ct);
        Assert.Equal(1, await RetentionSettings.PurgeAsync(db, Now, ct)); // recent (5 days) now beyond 3
    }

    public ValueTask DisposeAsync() => _h.DisposeAsync();
}
