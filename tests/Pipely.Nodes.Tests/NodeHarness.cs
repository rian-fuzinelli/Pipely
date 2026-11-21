using System.Text.Json;
using System.Text.Json.Nodes;
using Pipely.Engine.Expressions;
using Pipely.Sdk;

namespace Pipely.Nodes.Tests;

/// <summary>Builds a NodeContext the way the engine does: parameters resolved per item with real expressions.</summary>
internal static class NodeHarness
{
    public static NodeContext Context(object parameters, IReadOnlyList<JsonObject>? items = null, JsonObject? credential = null, TestLogger? logger = null)
    {
        var raw = JsonSerializer.SerializeToNode(parameters, JsonSerializerOptions.Web)!.AsObject();
        items ??= [[]];
        return new NodeContext(
            Guid.NewGuid(),
            "node",
            "Node",
            items,
            i => ExpressionEvaluator.Resolve(raw, new ExpressionScope(i < items.Count ? items[i] : null, new Dictionary<string, JsonObject?>(), Guid.Empty, DateTimeOffset.UnixEpoch)),
            _ => Task.FromResult(credential?.DeepClone().AsObject()),
            logger ?? new TestLogger());
    }

    public static JsonObject Item(object value) => JsonSerializer.SerializeToNode(value, JsonSerializerOptions.Web)!.AsObject();

    public static Task<NodeResult> RunAsync(INodeExecutor node, NodeContext context) =>
        node.ExecuteAsync(context, TestContext.Current.CancellationToken);
}

internal sealed class TestLogger : INodeLogger
{
    public List<string> Lines { get; } = [];

    public void LogInfo(string message) => Lines.Add($"info: {message}");

    public void LogWarning(string message) => Lines.Add($"warn: {message}");

    public void LogError(string message) => Lines.Add($"error: {message}");
}
