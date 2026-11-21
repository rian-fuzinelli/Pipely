namespace Pipely.Application.Executions;

/// <summary>Queue message (pipely.executions): run or resume this execution. Everything else is read from the database.</summary>
public sealed record ExecutionRequested(Guid ExecutionId);

/// <summary>Control message: stop this execution if it is running.</summary>
public sealed record CancelExecution(Guid ExecutionId);

public enum ExecutionEventKind
{
    Execution = 0,
    Node = 1,
    Log = 2,
}

/// <summary>Progress broadcast (pipely.events) from the Worker to the API, relayed to the UI over SignalR.</summary>
public sealed record ExecutionEvent(
    Guid ExecutionId,
    Guid FlowId,
    ExecutionEventKind Kind,
    string Status,
    DateTimeOffset At,
    string? NodeId = null,
    string? Message = null);
