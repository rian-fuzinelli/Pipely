using Pipely.Sdk;

namespace Pipely.Engine.Tests;

public sealed class NodeRegistryTests
{
    [PipelyNode("test.echo", Name = "Echo")]
    private sealed class Echo : INodeExecutor
    {
        public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
            Task.FromResult(NodeResult.Main(context.Items));
    }

    private sealed class NoAttribute : INodeExecutor
    {
        public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
            Task.FromResult(NodeResult.Empty);
    }

    [Fact]
    public void Get_RegisteredType_ReturnsDescriptor()
    {
        var registry = new NodeRegistry();
        registry.Register(typeof(Echo));

        var descriptor = registry.Get("test.echo");

        Assert.Equal("Echo", descriptor.Metadata.Name);
        Assert.Equal(typeof(Echo), descriptor.ExecutorType);
    }

    [Fact]
    public void Get_UnknownType_ThrowsUnknownNodeType()
    {
        var ex = Assert.Throws<UnknownNodeTypeException>(() => new NodeRegistry().Get("nope"));

        Assert.Equal("nope", ex.NodeType);
    }

    [Fact]
    public void Register_DuplicateOrInvalid_Throws()
    {
        var registry = new NodeRegistry();
        registry.Register(typeof(Echo));

        Assert.Throws<InvalidOperationException>(() => registry.Register(typeof(Echo)));
        Assert.Throws<ArgumentException>(() => registry.Register(typeof(NoAttribute)));
        Assert.Throws<ArgumentException>(() => registry.Register(typeof(string)));
    }
}
