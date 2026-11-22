extern alias worker;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Heartbeat = worker::Pipely.Worker.Heartbeat;
using HeartbeatOptions = worker::Pipely.Worker.HeartbeatOptions;

namespace Pipely.Worker.Tests;

public sealed class HeartbeatTests : IAsyncLifetime
{
    private readonly TriggerHarness _h = new(_ => { });
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"pipely-heartbeat-{Guid.NewGuid():N}");

    public async ValueTask InitializeAsync() => await _h.InitializeAsync();

    [Fact]
    public async Task Beat_TouchesTheFile_WhenTheDatabaseAnswers()
    {
        var heartbeat = new Heartbeat(
            _h.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new HeartbeatOptions { Path = _file }),
            TimeProvider.System,
            NullLogger<Heartbeat>.Instance);

        await heartbeat.BeatAsync(TestContext.Current.CancellationToken);

        Assert.True(File.Exists(_file));
        Assert.True(DateTimeOffset.UtcNow - File.GetLastWriteTimeUtc(_file) < TimeSpan.FromSeconds(10));
    }

    public async ValueTask DisposeAsync()
    {
        await _h.DisposeAsync();
        File.Delete(_file);
    }
}
