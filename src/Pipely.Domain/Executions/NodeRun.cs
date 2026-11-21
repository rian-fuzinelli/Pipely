namespace Pipely.Domain.Executions;

/// <summary>One attempt of one node inside an execution.</summary>
public sealed class NodeRun
{
    private NodeRun() { }

    public Guid Id { get; private set; }
    public Guid ExecutionId { get; private set; }
    public string NodeId { get; private set; } = string.Empty;
    public int Attempt { get; private set; }
    public NodeRunStatus Status { get; private set; }
    public string InputJson { get; private set; } = "[]";
    public string? OutputJson { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public string? Error { get; private set; }

    public static NodeRun Start(Guid executionId, string nodeId, int attempt, string inputJson, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        return new NodeRun
        {
            Id = Guid.CreateVersion7(),
            ExecutionId = executionId,
            NodeId = nodeId,
            Attempt = attempt,
            Status = NodeRunStatus.Running,
            InputJson = inputJson,
            StartedAt = now,
        };
    }

    public void Succeed(string outputJson, DateTimeOffset now)
    {
        EnsureRunning();
        Status = NodeRunStatus.Succeeded;
        OutputJson = outputJson;
        FinishedAt = now;
    }

    public void Fail(string error, DateTimeOffset now)
    {
        EnsureRunning();
        Status = NodeRunStatus.Failed;
        Error = error;
        FinishedAt = now;
    }

    public void Cancel(DateTimeOffset now)
    {
        EnsureRunning();
        Status = NodeRunStatus.Canceled;
        FinishedAt = now;
    }

    private void EnsureRunning()
    {
        if (Status != NodeRunStatus.Running)
        {
            throw new InvalidOperationException($"Node run already finished with status {Status}.");
        }
    }
}
