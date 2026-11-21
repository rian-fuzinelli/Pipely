namespace Pipely.Engine;

public sealed class FlowRunnerOptions
{
    public const string Section = "Engine";

    /// <summary>Applies to nodes without their own timeoutMs.</summary>
    public TimeSpan DefaultNodeTimeout { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan ExecutionTimeout { get; set; } = TimeSpan.FromMinutes(30);
}
