namespace Pipely.Domain.Executions;

public sealed class Execution
{
    private Execution() { }

    public Guid Id { get; private set; }
    public Guid FlowId { get; private set; }
    public Guid FlowVersionId { get; private set; }
    public TriggerKind Trigger { get; private set; }
    public ExecutionStatus Status { get; private set; }
    public DateTimeOffset QueuedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public string? Error { get; private set; }

    /// <summary>Set when this execution retries a failed one from its failing node.</summary>
    public Guid? ParentExecutionId { get; private set; }

    /// <summary>JSON array of items handed to the trigger node (file event, webhook body...). Stored so a lost message can be replayed.</summary>
    public string TriggerDataJson { get; private set; } = "[]";

    public bool IsFinished => Status is ExecutionStatus.Succeeded or ExecutionStatus.Failed or ExecutionStatus.Canceled;

    public static Execution Queue(
        Guid flowId,
        Guid flowVersionId,
        TriggerKind trigger,
        DateTimeOffset now,
        Guid? parentExecutionId = null,
        string triggerDataJson = "[]") =>
        new()
        {
            Id = Guid.CreateVersion7(),
            FlowId = flowId,
            FlowVersionId = flowVersionId,
            Trigger = trigger,
            Status = ExecutionStatus.Queued,
            QueuedAt = now,
            ParentExecutionId = parentExecutionId,
            TriggerDataJson = triggerDataJson,
        };

    public void Start(DateTimeOffset now)
    {
        // Running -> Running is allowed: a redelivered message resumes an orphaned execution.
        if (Status is not (ExecutionStatus.Queued or ExecutionStatus.Running))
        {
            throw new InvalidOperationException($"Cannot start an execution in status {Status}.");
        }

        Status = ExecutionStatus.Running;
        StartedAt ??= now;
    }

    public void Succeed(DateTimeOffset now) => Finish(ExecutionStatus.Succeeded, null, now);

    public void Fail(string error, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        Finish(ExecutionStatus.Failed, error, now);
    }

    public void Cancel(DateTimeOffset now) => Finish(ExecutionStatus.Canceled, null, now);

    private void Finish(ExecutionStatus status, string? error, DateTimeOffset now)
    {
        if (IsFinished)
        {
            throw new InvalidOperationException($"Execution already finished with status {Status}.");
        }

        Status = status;
        Error = error;
        FinishedAt = now;
    }
}
