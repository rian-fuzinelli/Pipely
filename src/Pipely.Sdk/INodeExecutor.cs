namespace Pipely.Sdk;

/// <summary>
/// The contract every node implements, built-in or plugin. Mark the class with <see cref="PipelyNodeAttribute"/>.
/// Implementations must be stateless: one instance may run many executions concurrently.
/// </summary>
public interface INodeExecutor
{
    Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken);
}
