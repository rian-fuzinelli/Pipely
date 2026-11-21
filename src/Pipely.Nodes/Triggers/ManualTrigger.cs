using Pipely.Sdk;

namespace Pipely.Nodes.Triggers;

/// <summary>Starts a flow from the "Run" button or the API; passes the request items through.</summary>
[PipelyNode("trigger.manual", Name = "Manual", Category = "Triggers", Icon = "play", Description = "Run the flow on demand.")]
public sealed class ManualTrigger : INodeExecutor
{
    public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
        Task.FromResult(NodeResult.Main(context.Items.Count > 0 ? context.Items : [[]]));
}
