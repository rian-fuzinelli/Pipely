using Pipely.Sdk;

namespace Pipely.Plugin.Hello;

/// <summary>Adds <c>greeting = "Hello, {name}!"</c> to every item.</summary>
[PipelyNode("hello.greet", Name = "Greet", Category = "Samples", Icon = "smile",
    Description = "Sample plugin node: greets the name given in the parameters.",
    ParametersSchema = """
    {"type":"object","required":["name"],"properties":{"name":{"type":"string","title":"Name"}}}
    """)]
public sealed class HelloNode : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var output = context.Items.Select((item, i) =>
        {
            var copy = item.DeepClone().AsObject();
            copy["greeting"] = $"Hello, {context.GetParameters(i)["name"]}!";
            return copy;
        }).ToList();

        context.Logger.LogInfo($"Greeted {output.Count} item(s).");
        return Task.FromResult(NodeResult.Main(output));
    }
}
