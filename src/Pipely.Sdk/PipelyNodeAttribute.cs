namespace Pipely.Sdk;

/// <summary>Describes a node type for the catalog and the editor palette.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PipelyNodeAttribute(string type) : Attribute
{
    /// <summary>Unique, namespaced id, e.g. "action.http". Triggers must start with "trigger.".</summary>
    public string Type { get; } = type;

    public string Name { get; init; } = type;
    public string Category { get; init; } = "Other";
    public string Description { get; init; } = string.Empty;
    public string Icon { get; init; } = "box";
    public int Version { get; init; } = 1;

    /// <summary>Output port names. Most nodes have a single "main" port; If has "true" and "false".</summary>
    public string[] Outputs { get; init; } = [NodeResult.MainPort];

    /// <summary>JSON Schema (draft 2020-12) of the node parameters; the editor renders its form from it.</summary>
    public string ParametersSchema { get; init; } = """{"type":"object","properties":{}}""";

    public bool IsTrigger => Type.StartsWith("trigger.", StringComparison.Ordinal);
}
