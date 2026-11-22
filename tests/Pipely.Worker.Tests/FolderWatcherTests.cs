extern alias worker;

using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Pipely.Domain.Executions;
using FolderWatcher = worker::Pipely.Worker.Scheduling.FolderWatcher;
using FolderWatchOptions = worker::Pipely.Worker.Scheduling.FolderWatchOptions;
using TriggerSyncOptions = worker::Pipely.Worker.Scheduling.TriggerSyncOptions;

namespace Pipely.Worker.Tests;

public sealed class FolderWatcherTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pipely-watch-").FullName;
    private readonly TriggerHarness _h = new(services => services
        .AddSingleton(Options.Create(new TriggerSyncOptions { SyncInterval = TimeSpan.FromMilliseconds(200) }))
        .AddSingleton(Options.Create(new FolderWatchOptions { Debounce = TimeSpan.FromMilliseconds(400), ScanInterval = TimeSpan.FromMilliseconds(500) }))
        .AddSingleton<FolderWatcher>());

    private FolderWatcher Watcher => _h.Services.GetRequiredService<FolderWatcher>();

    public async ValueTask InitializeAsync() => await _h.InitializeAsync();

    [Fact]
    public async Task BurstOfWritesToNewFile_StartsOneExecution_WithFileItem()
    {
        var ct = TestContext.Current.CancellationToken;
        var flowId = await _h.CreateFlowAsync("trigger.folder", new { path = _dir, filter = "*.csv" });
        await ((IHostedService)Watcher).StartAsync(ct);
        await WaitUntilWatchingAsync(flowId); // files present before the watch starts are baseline, not "created"

        var file = Path.Combine(_dir, "report.csv");
        for (var i = 0; i < 5; i++)
        {
            await File.AppendAllTextAsync(file, $"line {i}\n", ct);
            await Task.Delay(30, ct);
        }

        await File.WriteAllTextAsync(Path.Combine(_dir, "ignored.txt"), "x", ct);

        var execution = await WaitForSingleAsync(flowId);
        await Task.Delay(1500, ct); // nothing else should arrive
        await ((IHostedService)Watcher).StopAsync(ct);

        Assert.Single(await _h.ExecutionsAsync(flowId));
        Assert.Equal(TriggerKind.Folder, execution.Trigger);
        var item = JsonNode.Parse(execution.TriggerDataJson)![0]!;
        Assert.Equal("created", item["event"]!.GetValue<string>());
        Assert.Equal("report.csv", item["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task MissingFolder_IsReportedAsError_AndRecoversWhenCreated()
    {
        var ct = TestContext.Current.CancellationToken;
        var missing = Path.Combine(_dir, "later");
        var flowId = await _h.CreateFlowAsync("trigger.folder", new { path = missing });

        await Watcher.SyncOnceAsync(ct);
        Assert.NotNull(Watcher.Errors[flowId]);
        Assert.Equal(Watcher.Errors[flowId], await _h.TriggerErrorAsync(flowId)); // visible to the API and UI

        Directory.CreateDirectory(missing);
        await Watcher.SyncOnceAsync(ct);
        Assert.Null(Watcher.Errors[flowId]);
        Assert.Null(await _h.TriggerErrorAsync(flowId));
    }

    [Fact]
    public async Task DeactivatingFlowInError_ClearsItsTriggerError()
    {
        var ct = TestContext.Current.CancellationToken;
        var flowId = await _h.CreateFlowAsync("trigger.folder", new { path = Path.Combine(_dir, "missing") });
        await Watcher.SyncOnceAsync(ct);
        Assert.NotNull(await _h.TriggerErrorAsync(flowId));

        await _h.SetActiveAsync(flowId, false);
        await Watcher.SyncOnceAsync(ct);

        Assert.Null(await _h.TriggerErrorAsync(flowId));
    }

    [Fact]
    public async Task DeactivatingFlow_StopsWatching()
    {
        var ct = TestContext.Current.CancellationToken;
        var flowId = await _h.CreateFlowAsync("trigger.folder", new { path = _dir });
        await Watcher.SyncOnceAsync(ct);
        Assert.True(Watcher.Errors.ContainsKey(flowId));

        await _h.SetActiveAsync(flowId, false);
        await Watcher.SyncOnceAsync(ct);

        Assert.False(Watcher.Errors.ContainsKey(flowId));
    }

    private async Task WaitUntilWatchingAsync(Guid flowId)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (!(Watcher.Errors.TryGetValue(flowId, out var error) && error is null))
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException("The folder watch was never attached.");
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    private async Task<Execution> WaitForSingleAsync(Guid flowId)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if ((await _h.ExecutionsAsync(flowId)).SingleOrDefault() is { } execution)
            {
                return execution;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("No execution was started for the folder event.");
    }

    public async ValueTask DisposeAsync()
    {
        await _h.DisposeAsync();
        Directory.Delete(_dir, recursive: true);
    }
}
