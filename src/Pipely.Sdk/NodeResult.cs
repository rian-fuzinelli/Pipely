using System.Text.Json.Nodes;

namespace Pipely.Sdk;

/// <summary>Items emitted by a node, grouped by output port.</summary>
public sealed class NodeResult
{
    public const string MainPort = "main";

    private NodeResult(IReadOnlyDictionary<string, IReadOnlyList<JsonObject>> outputs) => Outputs = outputs;

    public IReadOnlyDictionary<string, IReadOnlyList<JsonObject>> Outputs { get; }

    public static NodeResult Main(IReadOnlyList<JsonObject> items) => new(new Dictionary<string, IReadOnlyList<JsonObject>> { [MainPort] = items });

    public static NodeResult Ports(IReadOnlyDictionary<string, IReadOnlyList<JsonObject>> outputs) => new(outputs);

    public static NodeResult Empty { get; } = Main([]);
}
