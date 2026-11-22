using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Application.Flows;
using Pipely.Domain.Executions;

namespace Pipely.Worker.Scheduling;

public sealed class FolderWatchOptions
{
    public const string Section = "Triggers:Folder";

    /// <summary>Events for the same file within this window collapse into one execution.</summary>
    public TimeSpan Debounce { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Full rescan interval; catches events FileSystemWatcher misses (e.g. on mounted volumes).</summary>
    public TimeSpan ScanInterval { get; set; } = TimeSpan.FromSeconds(60);
}

/// <summary>
/// One watcher per active flow whose trigger is <c>trigger.folder</c>. FileSystemWatcher gives fast events; a periodic
/// rescan backs it up. Events are debounced per file, then each starts one execution with
/// <c>{ event, path, name, directory }</c>. A missing or unreadable folder puts the watch in an error state that is
/// logged and retried on every sync.
/// </summary>
public sealed partial class FolderWatcher(
    IServiceScopeFactory scopes,
    IOptions<TriggerSyncOptions> syncOptions,
    IOptions<FolderWatchOptions> options,
    TimeProvider clock,
    ILogger<FolderWatcher> logger) : BackgroundService
{
    public const string TriggerType = "trigger.folder";
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);
    private readonly ConcurrentDictionary<Guid, Watch> _watches = new();

    /// <summary>Last error written to each flow's <c>TriggerError</c>, so the database is only touched on change.</summary>
    private readonly Dictionary<Guid, string?> _reported = [];

    /// <summary>Current watch state per flow, for diagnostics and tests.</summary>
    public IReadOnlyDictionary<Guid, string?> Errors => _watches.ToDictionary(kv => kv.Key, kv => kv.Value.Error);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextSync = DateTimeOffset.MinValue;
        var nextScan = clock.GetUtcNow() + options.Value.ScanInterval;
        using var timer = new PeriodicTimer(Tick, clock);
        do
        {
            try
            {
                var now = clock.GetUtcNow();
                if (now >= nextSync)
                {
                    await SyncOnceAsync(stoppingToken);
                    nextSync = now + syncOptions.Value.SyncInterval;
                }

                if (now >= nextScan)
                {
                    ScanAll();
                    nextScan = now + options.Value.ScanInterval;
                }

                await FlushAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogLoopFailed(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task SyncOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IPipelyDbContext>();
        var active = await TriggerLookup.FindAsync(db, TriggerType, ct);

        var desired = active.ToDictionary(a => a.FlowId);
        foreach (var flowId in _watches.Keys.Where(id => !desired.ContainsKey(id)))
        {
            if (_watches.TryRemove(flowId, out var stale))
            {
                stale.Dispose();
            }
        }

        foreach (var trigger in active)
        {
            var settings = WatchSettings.From(trigger);
            if (_watches.TryGetValue(trigger.FlowId, out var existing))
            {
                if (existing.Settings == settings && existing.Error is null)
                {
                    continue;
                }

                existing.Dispose();
            }

            var watch = new Watch(settings, clock);
            _watches[trigger.FlowId] = watch;
            if (watch.Error is { } error)
            {
                LogWatchFailed(trigger.FlowName, settings.Path, error);
            }
        }

        await ReportErrorsAsync(db, ct);
    }

    /// <summary>Mirrors each watch's error to its flow so the UI can show it; clears it when the watch stops.</summary>
    private async Task ReportErrorsAsync(IPipelyDbContext db, CancellationToken ct)
    {
        var current = _watches.ToDictionary(kv => kv.Key, kv => kv.Value.Error);
        var changes = current.Where(kv => !_reported.TryGetValue(kv.Key, out var last) || last != kv.Value)
            .Concat(_reported.Keys.Where(id => !current.ContainsKey(id)).Select(id => KeyValuePair.Create(id, (string?)null)))
            .ToList();

        foreach (var (flowId, error) in changes)
        {
            var message = error is { Length: > 1000 } ? error[..1000] : error;
            await db.Flows.Where(f => f.Id == flowId).ExecuteUpdateAsync(u => u.SetProperty(f => f.TriggerError, message), ct);
            if (current.ContainsKey(flowId))
            {
                _reported[flowId] = error;
            }
            else
            {
                _reported.Remove(flowId);
            }
        }
    }

    private void ScanAll()
    {
        foreach (var watch in _watches.Values)
        {
            watch.Scan();
        }
    }

    private async Task FlushAsync(CancellationToken ct)
    {
        foreach (var watch in _watches.Values)
        {
            foreach (var (path, kind) in watch.TakeSettled(options.Value.Debounce))
            {
                var item = new JsonObject
                {
                    ["event"] = kind,
                    ["path"] = path,
                    ["name"] = Path.GetFileName(path),
                    ["directory"] = Path.GetDirectoryName(path),
                };

                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ExecutionStarter>().StartAsync(
                    watch.Settings.FlowId, watch.Settings.FlowVersionId, TriggerKind.Folder, [item], cancellationToken: ct);
            }
        }
    }

    public override void Dispose()
    {
        foreach (var watch in _watches.Values)
        {
            watch.Dispose();
        }

        base.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Folder trigger of '{Flow}' cannot watch '{Path}': {Error}. Retrying on next sync.")]
    private partial void LogWatchFailed(string flow, string path, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Folder watcher loop failed")]
    private partial void LogLoopFailed(Exception ex);

    private sealed record WatchSettings(Guid FlowId, Guid FlowVersionId, string Path, string Filter, bool Created, bool Changed, bool Deleted)
    {
        public static WatchSettings From(ActiveTrigger trigger)
        {
            var events = trigger.Parameters["events"] is JsonArray array
                ? array.Select(e => e?.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : ["created"];
            return new WatchSettings(
                trigger.FlowId,
                trigger.FlowVersionId,
                trigger.Parameters.Optional("path") ?? string.Empty,
                trigger.Parameters.Optional("filter") is { Length: > 0 } filter ? filter : "*",
                events.Contains("created"),
                events.Contains("changed"),
                events.Contains("deleted"));
        }
    }

    /// <summary>Watcher, known-file snapshot and debounce buffer for one flow.</summary>
    private sealed class Watch : IDisposable
    {
        private readonly TimeProvider _clock;
        private readonly FileSystemWatcher? _watcher;
        private readonly Dictionary<string, (string Kind, DateTimeOffset At)> _pending = new(StringComparer.Ordinal);
        private readonly object _gate = new();
        private HashSet<string> _known = new(StringComparer.Ordinal);

        public Watch(WatchSettings settings, TimeProvider clock)
        {
            Settings = settings;
            _clock = clock;
            try
            {
                if (!Directory.Exists(settings.Path))
                {
                    throw new DirectoryNotFoundException("Folder does not exist.");
                }

                _known = List();
                _watcher = new FileSystemWatcher(settings.Path, settings.Filter)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    IncludeSubdirectories = false,
                };
                _watcher.Created += (_, e) => Record(e.FullPath, "created");
                _watcher.Changed += (_, e) => Record(e.FullPath, "changed");
                _watcher.Deleted += (_, e) => Record(e.FullPath, "deleted");
                _watcher.Renamed += (_, e) =>
                {
                    Record(e.OldFullPath, "deleted");
                    Record(e.FullPath, "created");
                };
                _watcher.Error += (_, e) => Error = e.GetException().Message;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Error = ex.Message;
            }
        }

        public WatchSettings Settings { get; }

        public string? Error { get; private set; }

        /// <summary>Backup for missed events: compares the folder with the last snapshot.</summary>
        public void Scan()
        {
            if (Error is not null)
            {
                return;
            }

            try
            {
                var current = List();
                foreach (var added in current.Except(_known))
                {
                    Record(added, "created");
                }

                foreach (var removed in _known.Except(current))
                {
                    Record(removed, "deleted");
                }
            }
            catch (IOException ex)
            {
                Error = ex.Message;
            }
        }

        /// <summary>Returns events whose file has been quiet for the debounce window.</summary>
        public List<(string Path, string Kind)> TakeSettled(TimeSpan debounce)
        {
            var now = _clock.GetUtcNow();
            lock (_gate)
            {
                var settled = _pending.Where(kv => now - kv.Value.At >= debounce).Select(kv => (kv.Key, kv.Value.Kind)).ToList();
                foreach (var (path, _) in settled)
                {
                    _pending.Remove(path);
                }

                return settled.Where(s => Wanted(s.Kind)).ToList();
            }
        }

        private void Record(string path, string kind)
        {
            if (!FileSystemName.MatchesSimpleExpression(Settings.Filter, Path.GetFileName(path)))
            {
                return;
            }

            lock (_gate)
            {
                if (kind == "deleted")
                {
                    if (!_known.Remove(path))
                    {
                        return;
                    }
                }
                else if (_known.Add(path))
                {
                    kind = "created";
                }
                else if (_pending.TryGetValue(path, out var earlier) && earlier.Kind == "created")
                {
                    kind = "created"; // writes right after creation are part of the same "new file" event
                }

                _pending[path] = (kind, _clock.GetUtcNow());
            }
        }

        private bool Wanted(string kind) => kind switch
        {
            "created" => Settings.Created,
            "changed" => Settings.Changed,
            _ => Settings.Deleted,
        };

        private HashSet<string> List() =>
            new(Directory.EnumerateFiles(Settings.Path, Settings.Filter, SearchOption.TopDirectoryOnly), StringComparer.Ordinal);

        public void Dispose() => _watcher?.Dispose();
    }
}
