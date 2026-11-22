using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Worker;

public sealed class HeartbeatOptions
{
    public const string Section = "Worker:Heartbeat";

    /// <summary>File touched while the Worker is healthy; the container health check checks its age.</summary>
    public string Path { get; set; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pipely-worker.alive");

    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(15);
}

/// <summary>
/// The Worker exposes no HTTP port, so its health is a file: touched on every interval while the database answers.
/// A stale file means the process is stuck or cannot reach SQLite.
/// </summary>
public sealed partial class Heartbeat(IServiceScopeFactory scopes, IOptions<HeartbeatOptions> options, TimeProvider clock, ILogger<Heartbeat> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Interval, clock);
        do
        {
            try
            {
                await BeatAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogUnhealthy(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task BeatAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (!await scope.ServiceProvider.GetRequiredService<PipelyDbContext>().Database.CanConnectAsync(ct))
        {
            throw new InvalidOperationException("The database is not reachable.");
        }

        await File.WriteAllTextAsync(options.Value.Path, clock.GetUtcNow().ToString("O"), ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Worker heartbeat skipped; the health check will report unhealthy")]
    private partial void LogUnhealthy(Exception ex);
}
