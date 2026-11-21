namespace Pipely.Domain.Flows;

/// <summary>Immutable snapshot of a flow definition. Executions always reference one.</summary>
public sealed class FlowVersion
{
    private FlowVersion() { }

    public Guid Id { get; private set; }
    public Guid FlowId { get; private set; }
    public int Number { get; private set; }
    public string DefinitionJson { get; private set; } = string.Empty;
    public DateTimeOffset PublishedAt { get; private set; }
    public Guid PublishedBy { get; private set; }

    internal static FlowVersion Create(Guid flowId, int number, string definitionJson, Guid publishedBy, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return new FlowVersion
        {
            Id = Guid.CreateVersion7(),
            FlowId = flowId,
            Number = number,
            DefinitionJson = definitionJson,
            PublishedBy = publishedBy,
            PublishedAt = now,
        };
    }
}
