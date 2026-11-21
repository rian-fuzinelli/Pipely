using Pipely.Domain.Executions;
using Pipely.Domain.Flows;

namespace Pipely.Domain.Tests;

public sealed class EntityTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Flow_Activate_RequiresPublishedVersion()
    {
        var flow = Flow.Create("  Inbox  ", Guid.NewGuid(), Now);

        Assert.Equal("Inbox", flow.Name);
        Assert.Throws<InvalidOperationException>(() => flow.Activate(Now));

        var version = flow.Publish(1, Guid.NewGuid(), Now);
        flow.Activate(Now);

        Assert.True(flow.IsActive);
        Assert.Equal(version.Id, flow.CurrentVersionId);
    }

    [Fact]
    public void Flow_EditingDraft_DoesNotChangePublishedVersion()
    {
        var flow = Flow.Create("f", Guid.NewGuid(), Now);
        flow.SaveDraft("""{"nodes":[],"edges":[],"v":1}""", Now);
        var v1 = flow.Publish(1, Guid.NewGuid(), Now);

        flow.SaveDraft("""{"nodes":[],"edges":[],"v":2}""", Now);

        Assert.Contains("\"v\":1", v1.DefinitionJson, StringComparison.Ordinal);
    }

    [Fact]
    public void Flow_SetTags_TrimsAndDeduplicates()
    {
        var flow = Flow.Create("f", Guid.NewGuid(), Now);

        flow.SetTags([" ops", "OPS", "", "csv"], Now);

        Assert.Equal(["ops", "csv"], flow.Tags);
    }

    [Fact]
    public void Execution_Lifecycle_AllowsResumeButNotDoubleFinish()
    {
        var execution = Execution.Queue(Guid.NewGuid(), Guid.NewGuid(), TriggerKind.Manual, Now);

        execution.Start(Now);
        execution.Start(Now.AddMinutes(1)); // redelivery resumes

        Assert.Equal(Now, execution.StartedAt);

        execution.Fail("boom", Now);

        Assert.Equal(ExecutionStatus.Failed, execution.Status);
        Assert.Throws<InvalidOperationException>(() => execution.Succeed(Now));
        Assert.Throws<InvalidOperationException>(() => execution.Start(Now));
    }

    [Fact]
    public void NodeRun_CannotFinishTwice()
    {
        var run = NodeRun.Start(Guid.NewGuid(), "n1", 1, "[]", Now);

        run.Succeed("[{}]", Now);

        Assert.Equal(NodeRunStatus.Succeeded, run.Status);
        Assert.Throws<InvalidOperationException>(() => run.Fail("x", Now));
    }
}
