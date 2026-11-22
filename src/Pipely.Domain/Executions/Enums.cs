namespace Pipely.Domain.Executions;

public enum TriggerKind
{
    Manual = 0,
    Cron = 1,
    Folder = 2,
    Webhook = 3,
}

public enum ExecutionStatus
{
    Queued = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3,
    Canceled = 4,
}

public enum NodeRunStatus
{
    Running = 0,
    Succeeded = 1,
    Failed = 2,
    Canceled = 3,
}

public enum LogSeverity
{
    Debug = 0,
    Information = 1,
    Warning = 2,
    Error = 3,
}
