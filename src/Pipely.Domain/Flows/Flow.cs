namespace Pipely.Domain.Flows;

public sealed class Flow
{
    private Flow() { }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public IReadOnlyList<string> Tags { get; private set; } = [];
    public string DraftDefinitionJson { get; private set; } = FlowDefinition.EmptyJson;
    public bool IsActive { get; private set; }
    public Guid? CurrentVersionId { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>
    /// Why the flow's trigger cannot run right now (e.g. a watched folder is missing), or null when it is fine.
    /// Written by the Worker, which owns the triggers; shown in the UI.
    /// </summary>
    public string? TriggerError { get; private set; }

    public static Flow Create(string name, Guid createdBy, DateTimeOffset now)
    {
        var flow = new Flow { Id = Guid.CreateVersion7(), CreatedBy = createdBy };
        flow.Rename(name, now);
        return flow;
    }

    public void Rename(string name, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        UpdatedAt = now;
    }

    public void SetTags(IEnumerable<string> tags, DateTimeOffset now)
    {
        Tags = [.. tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        UpdatedAt = now;
    }

    public void SaveDraft(string definitionJson, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(definitionJson);
        DraftDefinitionJson = definitionJson;
        UpdatedAt = now;
    }

    /// <summary>Freezes the current draft into a new immutable version. The caller validates the definition first.</summary>
    public FlowVersion Publish(int nextNumber, Guid publishedBy, DateTimeOffset now)
    {
        var version = FlowVersion.Create(Id, nextNumber, DraftDefinitionJson, publishedBy, now);
        CurrentVersionId = version.Id;
        UpdatedAt = now;
        return version;
    }

    public void Activate(DateTimeOffset now)
    {
        if (CurrentVersionId is null)
        {
            throw new InvalidOperationException("A flow must be published before it can be activated.");
        }

        IsActive = true;
        UpdatedAt = now;
    }

    public void Deactivate(DateTimeOffset now)
    {
        IsActive = false;
        UpdatedAt = now;
    }
}
