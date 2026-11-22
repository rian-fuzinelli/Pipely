using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Pipely.Application.Abstractions;
using Pipely.Domain.Executions;
using Pipely.Domain.Settings;

namespace Pipely.Application.Settings;

public static class RetentionSettings
{
    public const int MinDays = 1;
    public const int MaxDays = 3650;

    public static async Task<int> GetDaysAsync(IPipelyDbContext db, CancellationToken ct)
    {
        var value = await db.Settings.AsNoTracking().Where(s => s.Key == AppSetting.RetentionDays).Select(s => s.Value).SingleOrDefaultAsync(ct);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) ? days : AppSetting.DefaultRetentionDays;
    }

    public static async Task SetDaysAsync(IPipelyDbContext db, int days, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, MinDays);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(days, MaxDays);
        var text = days.ToString(CultureInfo.InvariantCulture);
        if (await db.Settings.SingleOrDefaultAsync(s => s.Key == AppSetting.RetentionDays, ct) is { } setting)
        {
            setting.Update(text);
        }
        else
        {
            db.Settings.Add(AppSetting.Create(AppSetting.RetentionDays, text));
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Deletes finished executions older than the retention window; node runs and logs go with them (FK cascade).
    /// Running or queued executions are never touched. Returns how many executions were removed.
    /// </summary>
    public static async Task<int> PurgeAsync(IPipelyDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var cutoff = now.AddDays(-await GetDaysAsync(db, ct));
        return await db.Executions
            .Where(e => e.FinishedAt != null && e.FinishedAt < cutoff)
            .Where(e => e.Status == ExecutionStatus.Succeeded || e.Status == ExecutionStatus.Failed || e.Status == ExecutionStatus.Canceled)
            .ExecuteDeleteAsync(ct);
    }
}
