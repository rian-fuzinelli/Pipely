namespace Pipely.Domain.Executions;

public sealed class LogEntry
{
    private LogEntry() { }

    public long Id { get; private set; }
    public Guid ExecutionId { get; private set; }
    public string? NodeId { get; private set; }
    public LogSeverity Level { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public DateTimeOffset Timestamp { get; private set; }

    public static LogEntry Create(Guid executionId, string? nodeId, LogSeverity level, string message, DateTimeOffset now) =>
        new() { ExecutionId = executionId, NodeId = nodeId, Level = level, Message = message, Timestamp = now };
}
