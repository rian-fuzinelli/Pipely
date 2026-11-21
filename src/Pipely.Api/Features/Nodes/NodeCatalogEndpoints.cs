using System.Text.Json;
using Pipely.Engine;
using Pipely.Infrastructure.Identity;

namespace Pipely.Api.Features.Nodes;

public sealed record NodeTypeDto(
    string Type,
    string Name,
    string Category,
    string Description,
    string Icon,
    int Version,
    bool IsTrigger,
    IReadOnlyList<string> Outputs,
    JsonElement ParametersSchema);

public static class NodeCatalogEndpoints
{
    /// <summary>Everything the editor palette and the parameter forms need, built-in and plugin nodes alike.</summary>
    public static RouteGroupBuilder MapNodeCatalog(this RouteGroupBuilder api)
    {
        api.MapGet("/nodes/catalog", (NodeRegistry registry) =>
                registry.All
                    .Select(d => d.Metadata)
                    .OrderBy(m => m.Category)
                    .ThenBy(m => m.Name)
                    .Select(m => new NodeTypeDto(
                        m.Type, m.Name, m.Category, m.Description, m.Icon, m.Version, m.IsTrigger, m.Outputs, JsonElement.Parse(m.ParametersSchema))))
            .WithTags("Nodes")
            .RequireAuthorization(Policies.Read);
        return api;
    }
}
