using Pipely.Domain.Flows;

namespace Pipely.Domain.Tests;

public sealed class FlowDefinitionTests
{
    private static bool IsTrigger(string type) => type.StartsWith("trigger.", StringComparison.Ordinal);

    private static FlowNode Node(string id, string type = "action.http") => new(id, type, id, 1, new NodePosition(0, 0));

    private static FlowEdge Edge(string from, string to, string port = "main") => new(from, port, to, "main");

    [Fact]
    public void Validate_LinearDag_HasNoErrors()
    {
        var def = new FlowDefinition([Node("t", "trigger.manual"), Node("a"), Node("b")], [Edge("t", "a"), Edge("a", "b")]);

        Assert.Empty(def.Validate(IsTrigger));
        Assert.Equal(["t", "a", "b"], def.TopologicalOrder()!.Select(n => n.Id));
    }

    [Fact]
    public void Validate_Cycle_IsRejected()
    {
        var def = new FlowDefinition([Node("t", "trigger.manual"), Node("a"), Node("b")], [Edge("t", "a"), Edge("a", "b"), Edge("b", "a")]);

        var error = Assert.Single(def.Validate(IsTrigger));
        Assert.Contains("cycle", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Validate_WrongTriggerCount_IsRejected(int triggers)
    {
        var nodes = Enumerable.Range(0, triggers).Select(i => Node($"t{i}", "trigger.manual")).Append(Node("a")).ToList();

        var errors = new FlowDefinition(nodes, []).Validate(IsTrigger);

        Assert.Contains(errors, e => e.Message.Contains("exactly one trigger", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_EdgeToMissingNode_IsRejected()
    {
        var def = new FlowDefinition([Node("t", "trigger.manual")], [Edge("t", "ghost")]);

        var error = Assert.Single(def.Validate(IsTrigger));
        Assert.Equal("ghost", error.NodeId);
    }

    [Fact]
    public void Validate_EdgeIntoTrigger_IsRejected()
    {
        var def = new FlowDefinition([Node("t", "trigger.manual"), Node("a")], [Edge("t", "a"), Edge("a", "t")]);

        Assert.Contains(def.Validate(IsTrigger), e => e.NodeId == "t");
    }

    [Fact]
    public void Validate_DuplicateIdsAndBadRetry_AreRejected()
    {
        var bad = Node("a") with { Retry = new RetryPolicy(MaxAttempts: 9) };
        var def = new FlowDefinition([Node("t", "trigger.manual"), bad, Node("a")], []);

        var errors = def.Validate(IsTrigger);

        Assert.Contains(errors, e => e.Message.Contains("Duplicate", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Message.Contains("Retry", StringComparison.Ordinal));
    }

    [Fact]
    public void ParseAndToJson_RoundTrip()
    {
        const string json = """
            {"nodes":[{"id":"t","type":"trigger.manual","name":"Start","typeVersion":1,"position":{"x":1,"y":2},"parameters":{"a":1}}],
             "edges":[]}
            """;

        var def = FlowDefinition.Parse(json);
        var again = FlowDefinition.Parse(def.ToJson());

        Assert.Equal("t", again.Nodes[0].Id);
        Assert.Equal(1, again.Nodes[0].Parameters!.Value.GetProperty("a").GetInt32());
    }
}
