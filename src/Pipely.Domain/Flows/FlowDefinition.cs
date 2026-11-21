using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pipely.Domain.Flows;

public sealed record NodePosition(double X, double Y);

public sealed record RetryPolicy(int MaxAttempts = 0, int BackoffMs = 1000)
{
    public const int MaxAllowedAttempts = 5;
}

public sealed record FlowNode(
    string Id,
    string Type,
    string Name,
    int TypeVersion,
    NodePosition Position,
    JsonElement? Parameters = null,
    Guid? CredentialId = null,
    RetryPolicy? Retry = null,
    int? TimeoutMs = null);

public sealed record FlowEdge(string From, string FromPort, string To, string ToPort);

public sealed record FlowValidationError(string? NodeId, string Message);

/// <summary>The graph a user draws in the editor: nodes plus directed edges between their ports.</summary>
public sealed record FlowDefinition(IReadOnlyList<FlowNode> Nodes, IReadOnlyList<FlowEdge> Edges)
{
    public const string EmptyJson = """{"nodes":[],"edges":[]}""";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static FlowDefinition Parse(string json) =>
        JsonSerializer.Deserialize<FlowDefinition>(json, JsonOptions)
        ?? throw new JsonException("Flow definition is empty.");

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>
    /// Structural validation. Whether a node type is a trigger is catalog knowledge, so the caller supplies it.
    /// </summary>
    public IReadOnlyList<FlowValidationError> Validate(Func<string, bool> isTriggerType)
    {
        ArgumentNullException.ThrowIfNull(isTriggerType);
        var errors = new List<FlowValidationError>();

        var duplicates = Nodes.GroupBy(n => n.Id).Where(g => g.Count() > 1).Select(g => g.Key);
        errors.AddRange(duplicates.Select(id => new FlowValidationError(id, "Duplicate node id.")));

        var triggers = Nodes.Count(n => isTriggerType(n.Type));
        if (triggers != 1)
        {
            errors.Add(new FlowValidationError(null, $"A flow needs exactly one trigger node (found {triggers})."));
        }

        foreach (var node in Nodes)
        {
            if (node.Retry is { } retry && (retry.MaxAttempts is < 0 or > RetryPolicy.MaxAllowedAttempts || retry.BackoffMs < 0))
            {
                errors.Add(new FlowValidationError(node.Id, $"Retry attempts must be between 0 and {RetryPolicy.MaxAllowedAttempts}."));
            }

            if (node.TimeoutMs is <= 0)
            {
                errors.Add(new FlowValidationError(node.Id, "Timeout must be positive."));
            }
        }

        var ids = Nodes.Select(n => n.Id).ToHashSet();
        foreach (var edge in Edges.Where(e => !ids.Contains(e.From) || !ids.Contains(e.To)))
        {
            errors.Add(new FlowValidationError(ids.Contains(edge.From) ? edge.To : edge.From, "Edge references a missing node."));
        }

        foreach (var node in Nodes.Where(n => isTriggerType(n.Type) && Edges.Any(e => e.To == n.Id)))
        {
            errors.Add(new FlowValidationError(node.Id, "A trigger cannot have incoming connections."));
        }

        if (errors.Count == 0 && TopologicalOrder() is null)
        {
            errors.Add(new FlowValidationError(null, "The flow contains a cycle."));
        }

        return errors;
    }

    /// <summary>Kahn's algorithm. Returns null when the graph has a cycle.</summary>
    public IReadOnlyList<FlowNode>? TopologicalOrder()
    {
        var inDegree = Nodes.ToDictionary(n => n.Id, _ => 0);
        foreach (var edge in Edges)
        {
            inDegree[edge.To]++;
        }

        var byId = Nodes.ToDictionary(n => n.Id);
        var ready = new Queue<string>(Nodes.Where(n => inDegree[n.Id] == 0).Select(n => n.Id));
        var order = new List<FlowNode>(Nodes.Count);

        while (ready.TryDequeue(out var id))
        {
            order.Add(byId[id]);
            foreach (var edge in Edges.Where(e => e.From == id))
            {
                if (--inDegree[edge.To] == 0)
                {
                    ready.Enqueue(edge.To);
                }
            }
        }

        return order.Count == Nodes.Count ? order : null;
    }
}
