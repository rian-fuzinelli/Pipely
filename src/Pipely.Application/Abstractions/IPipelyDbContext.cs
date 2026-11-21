using Microsoft.EntityFrameworkCore;
using Pipely.Domain.Credentials;
using Pipely.Domain.Executions;
using Pipely.Domain.Flows;
using Pipely.Domain.Settings;

namespace Pipely.Application.Abstractions;

/// <summary>Persistence seam for use cases. Implemented by the EF Core context in Infrastructure.</summary>
public interface IPipelyDbContext
{
    DbSet<Flow> Flows { get; }
    DbSet<FlowVersion> FlowVersions { get; }
    DbSet<Credential> Credentials { get; }
    DbSet<Execution> Executions { get; }
    DbSet<NodeRun> NodeRuns { get; }
    DbSet<LogEntry> LogEntries { get; }
    DbSet<AppSetting> Settings { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
