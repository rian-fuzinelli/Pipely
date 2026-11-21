using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Nodes.Logic;

/// <summary>Routes each item to "true" or "false" by evaluating <c>condition</c> against it.</summary>
[PipelyNode("logic.if", Name = "If", Category = "Logic", Icon = "split", Outputs = ["true", "false"],
    Description = "Split items by a condition, e.g. {{ $json.status !== 200 }}.",
    ParametersSchema = """
    {"type":"object","properties":{"condition":{"type":"string","title":"Condition","description":"Expression that returns true or false"}},
     "required":["condition"]}
    """)]
public sealed class IfNode : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var matched = new List<JsonObject>();
        var other = new List<JsonObject>();
        for (var i = 0; i < context.Items.Count; i++)
        {
            (context.GetParameters(i).Bool("condition") ? matched : other).Add(context.Items[i]);
        }

        return Task.FromResult(NodeResult.Ports(new Dictionary<string, IReadOnlyList<JsonObject>>
        {
            ["true"] = matched,
            ["false"] = other,
        }));
    }
}
