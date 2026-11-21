using Microsoft.EntityFrameworkCore;
using Pipely.Api.Common;
using Pipely.Application.Abstractions;
using Pipely.Application.Flows;
using Pipely.Application.Settings;
using Pipely.Infrastructure.Identity;
using Pipely.Infrastructure.Scheduling;

namespace Pipely.Api.Features.Schedules;

public sealed record ScheduleDto(
    Guid FlowId,
    string FlowName,
    string Cron,
    string TimeZone,
    string Overlap,
    bool IsActive,
    IReadOnlyList<DateTimeOffset> NextRuns,
    string? Error);

public sealed record SettingsDto(int RetentionDays);

public static class ScheduleEndpoints
{
    private const int NextRunCount = 5;

    public static RouteGroupBuilder MapSchedules(this RouteGroupBuilder api)
    {
        api.MapGet("/schedules", ListAsync).WithTags("Schedules").RequireAuthorization(Policies.Read);

        // Pausing a schedule is deactivating its flow: the Worker unschedules it on the next sync.
        api.MapPost("/schedules/{flowId:guid}/pause", (Guid flowId, IPipelyDbContext db, TimeProvider clock, CancellationToken ct) =>
                SetActiveAsync(flowId, false, db, clock, ct))
            .WithTags("Schedules").RequireAuthorization(Policies.Edit);
        api.MapPost("/schedules/{flowId:guid}/resume", (Guid flowId, IPipelyDbContext db, TimeProvider clock, CancellationToken ct) =>
                SetActiveAsync(flowId, true, db, clock, ct))
            .WithTags("Schedules").RequireAuthorization(Policies.Edit);

        var settings = api.MapGroup("/settings").WithTags("Settings").RequireAuthorization(Policies.Admin);
        settings.MapGet("/", async (IPipelyDbContext db, CancellationToken ct) => new SettingsDto(await RetentionSettings.GetDaysAsync(db, ct)));
        settings.MapPut("/", async (SettingsDto body, IPipelyDbContext db, CancellationToken ct) =>
        {
            if (body.RetentionDays is < RetentionSettings.MinDays or > RetentionSettings.MaxDays)
            {
                return Problems.Validation("retentionDays", $"Must be between {RetentionSettings.MinDays} and {RetentionSettings.MaxDays}.");
            }

            await RetentionSettings.SetDaysAsync(db, body.RetentionDays, ct);
            return Results.Ok(body);
        });

        return api;
    }

    private static async Task<List<ScheduleDto>> ListAsync(IPipelyDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var cronFlows = await TriggerLookup.FindAsync(db, "trigger.cron", ct, includeInactive: true);
        var active = await db.Flows.AsNoTracking().Where(f => f.IsActive).Select(f => f.Id).ToListAsync(ct);

        return [.. cronFlows.OrderBy(c => c.FlowName).Select(c =>
        {
            var cron = c.Parameters["cron"]?.ToString() ?? string.Empty;
            var zone = c.Parameters["timeZone"]?.ToString() ?? "UTC";
            var isActive = active.Contains(c.FlowId);
            var valid = CronSchedule.TryParse(cron, zone, out var expression, out var error);
            var next = valid && isActive ? CronSchedule.NextOccurrences(expression!, clock.GetUtcNow(), NextRunCount) : [];
            return new ScheduleDto(c.FlowId, c.FlowName, cron, zone, c.Parameters["overlap"]?.ToString() ?? "skip", isActive, next, error);
        })];
    }

    private static async Task<IResult> SetActiveAsync(Guid flowId, bool active, IPipelyDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (await db.Flows.SingleOrDefaultAsync(f => f.Id == flowId, ct) is not { } flow)
        {
            return Problems.NotFound();
        }

        if (active && flow.CurrentVersionId is null)
        {
            return Problems.Conflict("Publish the flow before resuming its schedule.");
        }

        if (active)
        {
            flow.Activate(clock.GetUtcNow());
        }
        else
        {
            flow.Deactivate(clock.GetUtcNow());
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
