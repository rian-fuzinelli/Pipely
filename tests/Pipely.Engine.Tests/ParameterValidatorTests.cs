using Pipely.Domain.Flows;
using Pipely.Sdk;

namespace Pipely.Engine.Tests;

public sealed class ParameterValidatorTests
{
    private static readonly NodeRegistry Registry = CreateRegistry();

    private static NodeRegistry CreateRegistry()
    {
        var registry = new NodeRegistry();
        registry.Register(typeof(StrictNode));
        return registry;
    }

    private static FlowDefinition Flow(params (string Id, string Name, string Parameters)[] nodes) =>
        FlowDefinition.Parse($$"""
            {"nodes":[{{string.Join(",", nodes.Select(n =>
                $$"""{"id":"{{n.Id}}","type":"test.strict","name":"{{n.Name}}","typeVersion":1,"position":{"x":0,"y":0},"parameters":{{n.Parameters}}}"""))}}],
             "edges":[]}
            """);

    [Fact]
    public void MissingOrBlankRequiredParameters_AreReportedOnTheNode_UsingTheirTitle()
    {
        var errors = ParameterValidator.Validate(Flow(("a", "A", """{"url":"  ","tags":[]}""")), Registry).ToList();

        Assert.All(errors, e => Assert.Equal("a", e.NodeId));
        Assert.Equal(["'Address' is required.", "'tags' is required."], errors.Select(e => e.Message).Order());
    }

    [Fact]
    public void RequiredParametersWithADefault_OrHoldingAnExpression_AreAccepted()
    {
        var errors = ParameterValidator.Validate(Flow(("a", "A", """{"url":"{{ $json.next }}","tags":["x"]}""")), Registry);

        Assert.Empty(errors);
    }

    [Fact]
    public void NodeReferences_MustMatchAnotherNodesIdOrName()
    {
        var definition = Flow(
            ("first", "Fetch", """{"url":"x","tags":["x"]}"""),
            ("second", "Use", """{"url":"{{ $node['first'].json.a }}{{ $node[\"Fetch\"].json.b }}{{ $node['ghost'].json.c }}","tags":["x"]}"""));

        var error = Assert.Single(ParameterValidator.Validate(definition, Registry));

        Assert.Equal("second", error.NodeId);
        Assert.Contains("$node['ghost']", error.Message, StringComparison.Ordinal);
    }

    [PipelyNode("test.strict", ParametersSchema = """
        {"type":"object","required":["url","tags","mode"],"properties":{
          "url":{"type":"string","title":"Address"},
          "tags":{"type":"array"},
          "mode":{"type":"string","default":"fast"}}}
        """)]
    private sealed class StrictNode : INodeExecutor
    {
        public Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken) =>
            Task.FromResult(NodeResult.Main(context.Items));
    }
}
