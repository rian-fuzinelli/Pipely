using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pipely.Domain.Credentials;
using Pipely.Domain.Executions;
using Pipely.Domain.Flows;
using Pipely.Domain.Settings;

namespace Pipely.Infrastructure.Persistence;

internal sealed class FlowConfiguration : IEntityTypeConfiguration<Flow>
{
    public void Configure(EntityTypeBuilder<Flow> b)
    {
        b.HasKey(f => f.Id);
        b.Property(f => f.Name).HasMaxLength(200).IsRequired();
        b.PrimitiveCollection(f => f.Tags);
        b.Property(f => f.DraftDefinitionJson).IsRequired();
        b.Property(f => f.TriggerError).HasMaxLength(1000);
        // No FK on CurrentVersionId: Flow <-> FlowVersion would be a cycle EF cannot insert in one SaveChanges.
        // Integrity is kept by Flow.Publish, which only points at a version it just created.
        b.HasIndex(f => f.Name);
    }
}

internal sealed class FlowVersionConfiguration : IEntityTypeConfiguration<FlowVersion>
{
    public void Configure(EntityTypeBuilder<FlowVersion> b)
    {
        b.HasKey(v => v.Id);
        b.Property(v => v.DefinitionJson).IsRequired();
        b.HasOne<Flow>().WithMany().HasForeignKey(v => v.FlowId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(v => new { v.FlowId, v.Number }).IsUnique();
    }
}

internal sealed class CredentialConfiguration : IEntityTypeConfiguration<Credential>
{
    public void Configure(EntityTypeBuilder<Credential> b)
    {
        b.HasKey(c => c.Id);
        b.Property(c => c.Name).HasMaxLength(200).IsRequired();
        b.Property(c => c.Type).HasMaxLength(64).IsRequired();
        b.Property(c => c.EncryptedData).IsRequired();
        b.HasIndex(c => c.Name).IsUnique();
    }
}

internal sealed class ExecutionConfiguration : IEntityTypeConfiguration<Execution>
{
    public void Configure(EntityTypeBuilder<Execution> b)
    {
        b.HasKey(e => e.Id);
        b.HasOne<Flow>().WithMany().HasForeignKey(e => e.FlowId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<FlowVersion>().WithMany().HasForeignKey(e => e.FlowVersionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Execution>().WithMany().HasForeignKey(e => e.ParentExecutionId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(e => new { e.FlowId, e.QueuedAt });
        b.HasIndex(e => new { e.Status, e.QueuedAt });
        b.HasIndex(e => e.FinishedAt);
    }
}

internal sealed class NodeRunConfiguration : IEntityTypeConfiguration<NodeRun>
{
    public void Configure(EntityTypeBuilder<NodeRun> b)
    {
        b.HasKey(r => r.Id);
        b.Property(r => r.NodeId).HasMaxLength(64).IsRequired();
        b.HasOne<Execution>().WithMany().HasForeignKey(r => r.ExecutionId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(r => new { r.ExecutionId, r.NodeId, r.Attempt }).IsUnique();
    }
}

internal sealed class LogEntryConfiguration : IEntityTypeConfiguration<LogEntry>
{
    public void Configure(EntityTypeBuilder<LogEntry> b)
    {
        b.HasKey(l => l.Id);
        b.Property(l => l.NodeId).HasMaxLength(64);
        b.Property(l => l.Message).IsRequired();
        b.HasOne<Execution>().WithMany().HasForeignKey(l => l.ExecutionId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(l => new { l.ExecutionId, l.Timestamp });
    }
}

internal sealed class AppSettingConfiguration : IEntityTypeConfiguration<AppSetting>
{
    public void Configure(EntityTypeBuilder<AppSetting> b)
    {
        b.HasKey(s => s.Key);
        b.Property(s => s.Key).HasMaxLength(100);
        b.Property(s => s.Value).IsRequired();
    }
}
