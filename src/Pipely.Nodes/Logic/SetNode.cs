using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Nodes.Logic;

/// <summary>Adds or overwrites fields on every item; values may be expressions evaluated per item.</summary>
[PipelyNode("logic.set", Name = "Set", Category = "Logic", Icon = "pencil",
    Description = "Set values on items and optionally drop all other fields.",
    ParametersSchema = """
    {"type":"object","properties":{
      "fields":{"type":"array","title":"Fields","items":{"type":"object","required":["name"],"properties":{
        "name":{"type":"string","title":"Name"},"value":{"title":"Value"}}}},
      "keepOnlySet":{"type":"boolean","title":"Keep only these fields","default":false}},
     "required":["fields"]}
    """)]
public sealed class SetNode : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var output = new List<JsonObject>(context.Items.Count);
        for (var i = 0; i < context.Items.Count; i++)
        {
            var p = context.GetParameters(i);
            var item = p.Bool("keepOnlySet") ? [] : context.Items[i].DeepClone().AsObject();
            foreach (var field in p.Array("fields").OfType<JsonObject>())
            {
                item[field.Required("name")] = field["value"]?.DeepClone();
            }

            output.Add(item);
        }

        return Task.FromResult(NodeResult.Main(output));
    }
}
