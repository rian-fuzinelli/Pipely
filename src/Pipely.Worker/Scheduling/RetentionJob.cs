using Pipely.Application.Abstractions;
using Pipely.Application.Settings;

namespace Pipely.Worker.Scheduling;

/// <summary>Once at startup and then daily, deletes finished executions older than the retention setting.</summary>
public sealed partial class RetentionJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RetentionJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var removed = await RetentionSettings.PurgeAsync(scope.ServiceProvider.GetRequiredService<IPipelyDbContext>(), clock.GetUtcNow(), stoppingToken);
                if (removed > 0)
                {
                    LogPurged(removed);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention removed {Count} old executions")]
    private partial void LogPurged(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Retention purge failed")]
    private partial void LogFailed(Exception ex);
}
