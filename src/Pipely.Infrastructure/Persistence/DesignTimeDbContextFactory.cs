using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Pipely.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef` to create migrations.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PipelyDbContext>
{
    public PipelyDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PipelyDbContext>().UseSqlite("Data Source=design.db").Options);
}
