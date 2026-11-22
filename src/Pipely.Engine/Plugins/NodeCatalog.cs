using System.Reflection;

namespace Pipely.Engine.Plugins;

/// <summary>Built-in nodes plus plugins, as both the API (catalog, validation) and the Worker (execution) see them.</summary>
public sealed record NodeCatalog(NodeRegistry Registry, IReadOnlyList<PluginInfo> Plugins)
{
    public static NodeCatalog Build(Assembly builtInNodes, string pluginsPath)
    {
        var registry = new NodeRegistry();
        registry.RegisterAssembly(builtInNodes);
        return new NodeCatalog(registry, PluginLoader.LoadAll(pluginsPath, registry));
    }
}
