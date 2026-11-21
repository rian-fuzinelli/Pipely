using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pipely.Application.Abstractions;
using Pipely.Domain.Credentials;
using Pipely.Domain.Executions;
using Pipely.Domain.Flows;
using Pipely.Domain.Settings;

namespace Pipely.Infrastructure.Persistence;

public sealed class PipelyDbContext(DbContextOptions<PipelyDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IPipelyDbContext
{
    public DbSet<Flow> Flows => Set<Flow>();
    public DbSet<FlowVersion> FlowVersions => Set<FlowVersion>();
    public DbSet<Credential> Credentials => Set<Credential>();
    public DbSet<Execution> Executions => Set<Execution>();
    public DbSet<NodeRun> NodeRuns => Set<NodeRun>();
    public DbSet<LogEntry> LogEntries => Set<LogEntry>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite cannot compare/order DateTimeOffset natively; store as sortable UTC ticks.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(PipelyDbContext).Assembly);
    }
}
