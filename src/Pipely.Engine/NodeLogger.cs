using Pipely.Domain.Executions;
using Pipely.Sdk;

namespace Pipely.Engine;

/// <summary>
/// Collects node log lines for persistence and masks every secret value revealed during the execution.
/// </summary>
internal sealed class NodeLogger(Guid executionId, string? nodeId, SecretMask mask, TimeProvider clock) : INodeLogger
{
    private readonly List<LogEntry> _entries = [];

    public IReadOnlyList<LogEntry> Entries => _entries;

    public void LogInfo(string message) => Add(LogSeverity.Information, message);

    public void LogWarning(string message) => Add(LogSeverity.Warning, message);

    public void LogError(string message) => Add(LogSeverity.Error, message);

    private void Add(LogSeverity level, string message) =>
        _entries.Add(LogEntry.Create(executionId, nodeId, level, mask.Apply(message), clock.GetUtcNow()));
}

/// <summary>Secrets seen in this execution; any of them appearing in a log or error becomes "***".</summary>
internal sealed class SecretMask
{
    // Very short values would mask ordinary words; they are not meaningful secrets anyway.
    private const int MinSecretLength = 4;
    private readonly HashSet<string> _secrets = new(StringComparer.Ordinal);

    public void Add(string? secret)
    {
        if (secret is { Length: >= MinSecretLength })
        {
            _secrets.Add(secret);
        }
    }

    public string Apply(string text) =>
        _secrets.OrderByDescending(s => s.Length).Aggregate(text, (current, secret) => current.Replace(secret, "***", StringComparison.Ordinal));
}
