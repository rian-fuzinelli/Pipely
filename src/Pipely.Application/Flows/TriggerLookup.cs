using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Pipely.Application.Abstractions;
using Pipely.Domain.Flows;

namespace Pipely.Application.Flows;

/// <summary>An active flow whose published version starts with a trigger of a given type.</summary>
public sealed record ActiveTrigger(Guid FlowId, string FlowName, Guid FlowVersionId, JsonObject Parameters);

public static class TriggerLookup
{
    /// <summary>Active flows whose current version's trigger node is <paramref name="triggerType"/>.</summary>
    public static async Task<List<ActiveTrigger>> FindAsync(IPipelyDbContext db, string triggerType, CancellationToken ct, bool includeInactive = false)
    {
        var rows = await db.Flows.AsNoTracking()
            .Where(f => (includeInactive || f.IsActive) && f.CurrentVersionId != null)
            .Join(db.FlowVersions.AsNoTracking(), f => f.CurrentVersionId, v => v.Id, (f, v) => new { f.Id, f.Name, VersionId = v.Id, v.DefinitionJson })
            .Where(x => x.DefinitionJson.Contains(triggerType))
            .ToListAsync(ct);

        return [.. rows
            .Select(r => (r, node: FlowDefinition.Parse(r.DefinitionJson).Nodes.FirstOrDefault(n => n.Type == triggerType)))
            .Where(x => x.node is not null)
            .Select(x => new ActiveTrigger(x.r.Id, x.r.Name, x.r.VersionId, Parameters(x.node!)))];
    }

    public static JsonObject Parameters(FlowNode node) =>
        node.Parameters is { ValueKind: JsonValueKind.Object } p ? JsonNode.Parse(p.GetRawText())!.AsObject() : [];
}
