namespace Pipely.Application.Flows;

/// <summary>
/// Node type ids are namespaced by category (e.g. "trigger.cron", "action.http").
/// Until the node catalog exists, the "trigger." prefix is what marks a trigger.
/// </summary>
public static class NodeTypes
{
    public const string TriggerPrefix = "trigger.";

    public static bool IsTrigger(string type) => type.StartsWith(TriggerPrefix, StringComparison.Ordinal);
}
