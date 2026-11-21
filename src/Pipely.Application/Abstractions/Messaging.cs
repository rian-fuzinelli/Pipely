using System.Text.Json.Nodes;
using Pipely.Application.Executions;

namespace Pipely.Application.Abstractions;

/// <summary>Sends work and control messages to the Worker.</summary>
public interface IExecutionDispatcher
{
    Task EnqueueAsync(ExecutionRequested message, CancellationToken cancellationToken = default);

    Task CancelAsync(CancelExecution message, CancellationToken cancellationToken = default);
}

/// <summary>Publishes execution progress. Best effort: losing an event never fails an execution.</summary>
public interface IExecutionEvents
{
    Task PublishAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken = default);
}

/// <summary>Decrypts stored credentials for the engine. Implemented with Data Protection in Infrastructure.</summary>
public interface ICredentialVault
{
    Task<JsonObject?> GetAsync(Guid credentialId, CancellationToken cancellationToken = default);
}
