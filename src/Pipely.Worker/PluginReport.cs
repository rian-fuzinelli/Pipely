using Pipely.Engine.Plugins;

namespace Pipely.Worker;

/// <summary>Logs, at startup, which plugins loaded and why the others did not.</summary>
public sealed partial class PluginReport(NodeCatalog catalog, ILogger<PluginReport> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var plugin in catalog.Plugins)
        {
            if (plugin.Loaded)
            {
                LogLoaded(plugin.Name, plugin.NodeTypes);
            }
            else
            {
                LogRejected(plugin.Name, plugin.Error ?? "unknown error");
            }
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Plugin '{Plugin}' loaded: {NodeTypes}")]
    private partial void LogLoaded(string plugin, IReadOnlyList<string> nodeTypes);

    [LoggerMessage(Level = LogLevel.Error, Message = "Plugin '{Plugin}' was not loaded: {Error}")]
    private partial void LogRejected(string plugin, string error);
}
