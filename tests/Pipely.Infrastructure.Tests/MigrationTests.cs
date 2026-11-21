using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Pipely.Domain.Executions;
using Pipely.Domain.Flows;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Infrastructure.Tests;

public sealed class MigrationTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pipely-{Guid.NewGuid():N}.db");

    private PipelyDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<PipelyDbContext>().UseSqlite($"Data Source={_path};Pooling=False").Options);

    [Fact]
    public async Task Migrations_UpDownUp_Succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = CreateContext();
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(cancellationToken: ct);
        await migrator.MigrateAsync(Migration.InitialDatabase, cancellationToken: ct);

        Assert.Empty(await db.Database.GetAppliedMigrationsAsync(ct));

        await migrator.MigrateAsync(cancellationToken: ct);

        Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
    }

    [Fact]
    public async Task Model_PersistsAndOrdersByDateTimeOffset()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTimeOffset(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);
        await using (var db = CreateContext())
        {
            await db.Database.MigrateAsync(ct);
            var flow = Flow.Create("f", Guid.NewGuid(), now);
            flow.SetTags(["a", "b"], now);
            var version = flow.Publish(1, Guid.NewGuid(), now);
            db.AddRange(flow, version);
            await db.SaveChangesAsync(ct);

            db.Executions.AddRange(
                Execution.Queue(flow.Id, version.Id, TriggerKind.Manual, now.AddMinutes(5)),
                Execution.Queue(flow.Id, version.Id, TriggerKind.Cron, now));
            await db.SaveChangesAsync(ct);
        }

        await using (var db = CreateContext())
        {
            var flow = await db.Flows.SingleAsync(ct);
            var triggers = await db.Executions.OrderBy(e => e.QueuedAt).Select(e => e.Trigger).ToListAsync(ct);

            Assert.Equal(["a", "b"], flow.Tags);
            Assert.Equal([TriggerKind.Cron, TriggerKind.Manual], triggers);
        }
    }

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(_path + suffix);
        }
    }
}
