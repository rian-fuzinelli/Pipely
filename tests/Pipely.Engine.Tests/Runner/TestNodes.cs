using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Engine.Tests.Runner;

[PipelyNode("trigger.test")]
internal sealed class TriggerNode : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
        Task.FromResult(NodeResult.Main(context.Items));
}

/// <summary>Copies each item and sets <c>parameters.field = parameters.value</c> (expressions resolved per item).</summary>
[PipelyNode("test.set")]
internal sealed class SetNode : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var output = context.Items.Select((item, i) =>
        {
            var p = context.GetParameters(i);
            var copy = item.DeepClone().AsObject();
            copy[p["field"]!.GetValue<string>()] = p["value"]?.DeepClone();
            return copy;
        }).ToList();
        return Task.FromResult(NodeResult.Main(output));
    }
}

[PipelyNode("test.if", Outputs = ["true", "false"])]
internal sealed class IfNode : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var groups = context.Items.Select((item, i) => (item, ok: context.GetParameters(i)["condition"]!.GetValue<bool>())).ToList();
        return Task.FromResult(NodeResult.Ports(new Dictionary<string, IReadOnlyList<JsonObject>>
        {
            ["true"] = groups.Where(g => g.ok).Select(g => g.item).ToList(),
            ["false"] = groups.Where(g => !g.ok).Select(g => g.item).ToList(),
        }));
    }
}

/// <summary>Fails while <see cref="FailureBudget.Remaining"/> is positive, then passes items through.</summary>
[PipelyNode("test.flaky")]
internal sealed class FlakyNode(FailureBudget budget) : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        budget.Calls++;
        if (budget.Remaining-- > 0)
        {
            throw new InvalidOperationException("boom");
        }

        return Task.FromResult(NodeResult.Main(context.Items));
    }
}

internal sealed class FailureBudget
{
    public int Remaining { get; set; }
    public int Calls { get; set; }
}

[PipelyNode("test.hang")]
internal sealed class HangNode : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return NodeResult.Empty;
    }
}

[PipelyNode("test.leak")]
internal sealed class LeakyNode : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var credential = await context.GetCredentialAsync(cancellationToken);
        var token = credential!["token"]!.GetValue<string>();
        context.Logger.LogInfo($"calling with token {token}");
        throw new InvalidOperationException($"401 for token {token}");
    }
}

[PipelyNode("test.empty")]
internal sealed class EmptyNode : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) => Task.FromResult(NodeResult.Empty);
}
