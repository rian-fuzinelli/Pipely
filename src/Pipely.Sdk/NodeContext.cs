using System.Text.Json.Nodes;

namespace Pipely.Sdk;

/// <summary>Everything a node needs to run. Built by the engine for each node attempt.</summary>
public sealed class NodeContext(
    Guid executionId,
    string nodeId,
    string nodeName,
    IReadOnlyList<JsonObject> items,
    Func<int, JsonObject> resolveParameters,
    Func<CancellationToken, Task<JsonObject?>> getCredential,
    INodeLogger logger)
{
    public Guid ExecutionId { get; } = executionId;
    public string NodeId { get; } = nodeId;
    public string NodeName { get; } = nodeName;

    /// <summary>Input items, concatenated from every incoming connection.</summary>
    public IReadOnlyList<JsonObject> Items { get; } = items;

    public INodeLogger Logger { get; } = logger;

    /// <summary>Parameters with <c>{{ }}</c> expressions resolved against item <paramref name="itemIndex"/> (<c>$json</c>).</summary>
    public JsonObject GetParameters(int itemIndex = 0) => resolveParameters(itemIndex);

    /// <summary>Decrypted credential attached to the node, or null. Its values are masked in logs.</summary>
    public Task<JsonObject?> GetCredentialAsync(CancellationToken cancellationToken = default) => getCredential(cancellationToken);
}

public interface INodeLogger
{
    void LogInfo(string message);
    void LogWarning(string message);
    void LogError(string message);
}
