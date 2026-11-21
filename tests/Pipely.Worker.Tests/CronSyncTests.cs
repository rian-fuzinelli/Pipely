extern alias worker;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pipely.Domain.Executions;
using Pipely.Infrastructure.Scheduling;
using Quartz;
using CronFireJob = worker::Pipely.Worker.Scheduling.CronFireJob;
using CronSync = worker::Pipely.Worker.Scheduling.CronSync;
using TriggerSyncOptions = worker::Pipely.Worker.Scheduling.TriggerSyncOptions;

namespace Pipely.Worker.Tests;

public sealed class CronSyncTests : IAsyncLifetime
{
    private readonly TriggerHarness _h = new(services => services
        .AddSingleton(Options.Create(new TriggerSyncOptions()))
        .AddSingleton<CronSync>()
        .AddTransient<CronFireJob>());

    private CronSync Sync => _h.Services.GetRequiredService<CronSync>();

    private async Task<IScheduler> SchedulerAsync() => await _h.Services.GetRequiredService<ISchedulerFactory>().GetScheduler();

    public ValueTask InitializeAsync() => new(_h.InitializeAsync());

    [Fact]
    public async Task Sync_SchedulesActiveCronFlows_AndRemovesDeactivatedOnes()
    {
        var ct = TestContext.Current.CancellationToken;
        var active = await _h.CreateFlowAsync("trigger.cron", new { cron = "*/15 * * * *", timeZone = "UTC" });
        var inactive = await _h.CreateFlowAsync("trigger.cron", new { cron = "0 * * * *" }, active: false);
        var manual = await _h.CreateFlowAsync("trigger.manual", new { });

        var scheduled = await Sync.SyncOnceAsync(ct);
        var trigger = (ICronTrigger)(await (await SchedulerAsync()).GetTriggersOfJob(new JobKey(active.ToString(), "cron"), ct)).Single();

        Assert.Equal([active], scheduled);
        Assert.Equal("0 */15 * * * ?", trigger.CronExpressionString);
        Assert.DoesNotContain(inactive, scheduled);
        Assert.DoesNotContain(manual, scheduled);

        await _h.SetActiveAsync(active, false);
        Assert.Empty(await Sync.SyncOnceAsync(ct));
        Assert.Null(await (await SchedulerAsync()).GetJobDetail(new JobKey(active.ToString(), "cron"), ct));
    }

    [Fact]
    public async Task Sync_SkipsInvalidCron_WithoutBreakingOthers()
    {
        var ct = TestContext.Current.CancellationToken;
        var bad = await _h.CreateFlowAsync("trigger.cron", new { cron = "every minute" });
        var good = await _h.CreateFlowAsync("trigger.cron", new { cron = "0 9 * * 1-5", timeZone = "America/Sao_Paulo" });

        var scheduled = await Sync.SyncOnceAsync(ct);

        Assert.Equal([good], scheduled);
        Assert.DoesNotContain(bad, scheduled);
    }

    [Fact]
    public async Task Fire_StartsCronExecution_AndSkipsWhenPreviousStillRunning()
    {
        var ct = TestContext.Current.CancellationToken;
        var skip = await _h.CreateFlowAsync("trigger.cron", new { cron = "0 0 1 1 *" });
        var queue = await _h.CreateFlowAsync("trigger.cron", new { cron = "0 0 1 1 *", overlap = "queue" });
        await Sync.SyncOnceAsync(ct);
        var scheduler = await SchedulerAsync();

        await scheduler.TriggerJob(new JobKey(skip.ToString(), "cron"), ct);
        await WaitForAsync(async () => (await _h.ExecutionsAsync(skip)).Count == 1);
        var first = Assert.Single(await _h.ExecutionsAsync(skip));

        await _h.AddRunningExecutionAsync(queue);
        await scheduler.TriggerJob(new JobKey(skip.ToString(), "cron"), ct); // first is still Queued -> skipped
        await scheduler.TriggerJob(new JobKey(queue.ToString(), "cron"), ct); // overlap = queue -> starts anyway
        await WaitForAsync(async () => (await _h.ExecutionsAsync(queue)).Count == 2);
        await Task.Delay(300, ct);

        Assert.Equal(TriggerKind.Cron, first.Trigger);
        Assert.Contains("firedAt", first.TriggerDataJson, StringComparison.Ordinal);
        Assert.Single(await _h.ExecutionsAsync(skip));
        Assert.Contains(first.Id, _h.Dispatcher.Enqueued);
    }

    [Theory]
    [InlineData("0 9 * * 1-5", "0 0 9 ? * 2-6")]
    [InlineData("30 8 1 * *", "0 30 8 1 * ?")]
    [InlineData("0 0 * * 0,6", "0 0 0 ? * 1,7")]
    public void CronSchedule_TranslatesClassicCronToQuartz(string cron, string quartz)
    {
        Assert.True(CronSchedule.TryParse(cron, "UTC", out var expression, out _));
        Assert.Equal(quartz, expression!.ToString());
    }

    [Theory]
    [InlineData("* * *", "UTC")]
    [InlineData("0 0 1 * 1", "UTC")]
    [InlineData("0 0 * * *", "Mars/Olympus")]
    public void CronSchedule_RejectsInvalidInput(string cron, string zone)
    {
        Assert.False(CronSchedule.TryParse(cron, zone, out _, out var error));
        Assert.NotNull(error);
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (!await condition())
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException();
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    public ValueTask DisposeAsync() => _h.DisposeAsync();
}
