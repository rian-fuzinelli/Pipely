using Pipely.Engine.Plugins;
using Pipely.Infrastructure.Identity;

namespace Pipely.Api.Features.Nodes;

public static class PluginEndpoints
{
    /// <summary>Which plugin folders were found and whether they loaded (Admin troubleshooting).</summary>
    public static RouteGroupBuilder MapPlugins(this RouteGroupBuilder api)
    {
        api.MapGet("/plugins", (NodeCatalog catalog) => catalog.Plugins.Select(p => new { p.Name, p.Loaded, p.Error, p.NodeTypes }))
            .WithTags("Nodes")
            .RequireAuthorization(Policies.Admin);
        return api;
    }
}
