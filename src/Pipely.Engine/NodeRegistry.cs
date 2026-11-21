using System.Reflection;
using Pipely.Sdk;

namespace Pipely.Engine;

public sealed class UnknownNodeTypeException(string type) : Exception($"Unknown node type '{type}'.")
{
    public string NodeType { get; } = type;
}

public sealed record NodeDescriptor(PipelyNodeAttribute Metadata, Type ExecutorType);

/// <summary>Maps node type ids to executors. Built once at startup from built-in and plugin assemblies.</summary>
public sealed class NodeRegistry
{
    private readonly Dictionary<string, NodeDescriptor> _nodes = new(StringComparer.Ordinal);

    public IReadOnlyCollection<NodeDescriptor> All => _nodes.Values;

    public void Register(Type executorType)
    {
        ArgumentNullException.ThrowIfNull(executorType);
        var metadata = executorType.GetCustomAttribute<PipelyNodeAttribute>()
            ?? throw new ArgumentException($"{executorType} is missing [PipelyNode].", nameof(executorType));

        if (!typeof(INodeExecutor).IsAssignableFrom(executorType) || executorType.IsAbstract)
        {
            throw new ArgumentException($"{executorType} must be a concrete {nameof(INodeExecutor)}.", nameof(executorType));
        }

        if (!_nodes.TryAdd(metadata.Type, new NodeDescriptor(metadata, executorType)))
        {
            throw new InvalidOperationException($"Node type '{metadata.Type}' is registered twice.");
        }
    }

    /// <summary>Registers every concrete <see cref="INodeExecutor"/> marked with <see cref="PipelyNodeAttribute"/>.</summary>
    public void RegisterAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        foreach (var type in assembly.GetTypes().Where(t => t.GetCustomAttribute<PipelyNodeAttribute>() is not null))
        {
            Register(type);
        }
    }

    public bool Contains(string type) => _nodes.ContainsKey(type);

    public NodeDescriptor Get(string type) =>
        _nodes.TryGetValue(type, out var descriptor) ? descriptor : throw new UnknownNodeTypeException(type);
}
