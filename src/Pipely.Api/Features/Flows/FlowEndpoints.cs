using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pipely.Api.Common;
using Pipely.Application.Abstractions;
using Pipely.Application.Flows;
using Pipely.Domain.Flows;
using Pipely.Engine;
using Pipely.Infrastructure.Identity;
using Pipely.Infrastructure.Scheduling;

namespace Pipely.Api.Features.Flows;

public sealed record FlowSummary(
    Guid Id, string Name, IReadOnlyList<string> Tags, bool IsActive, Guid? CurrentVersionId, DateTimeOffset UpdatedAt, string? TriggerError);

public sealed record FlowDetail(
    Guid Id, string Name, IReadOnlyList<string> Tags, bool IsActive, Guid? CurrentVersionId, DateTimeOffset UpdatedAt, string? TriggerError,
    JsonElement Definition);

public sealed record FlowVersionDto(Guid Id, int Number, DateTimeOffset PublishedAt, Guid PublishedBy);

public sealed record CreateFlow(string Name, IReadOnlyList<string>? Tags);

public sealed record UpdateFlow(string Name, IReadOnlyList<string>? Tags, JsonElement? Definition);

public static class FlowEndpoints
{
    public static RouteGroupBuilder MapFlows(this RouteGroupBuilder api)
    {
        var read = api.MapGroup("/flows").WithTags("Flows").RequireAuthorization(Policies.Read);
        var edit = api.MapGroup("/flows").WithTags("Flows").RequireAuthorization(Policies.Edit);

        read.MapGet("/", async (IPipelyDbContext db, CancellationToken ct) =>
            await db.Flows.AsNoTracking()
                .OrderByDescending(f => f.UpdatedAt)
                .Select(f => new FlowSummary(f.Id, f.Name, f.Tags, f.IsActive, f.CurrentVersionId, f.UpdatedAt, f.TriggerError))
                .ToListAsync(ct));

        read.MapGet("/{id:guid}", async (Guid id, IPipelyDbContext db, CancellationToken ct) =>
            await db.Flows.AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, ct) is { } flow
                ? Results.Ok(ToDetail(flow))
                : Problems.NotFound());

        read.MapGet("/{id:guid}/versions", async (Guid id, IPipelyDbContext db, CancellationToken ct) =>
            await db.FlowVersions.AsNoTracking()
                .Where(v => v.FlowId == id)
                .OrderByDescending(v => v.Number)
                .Select(v => new FlowVersionDto(v.Id, v.Number, v.PublishedAt, v.PublishedBy))
                .ToListAsync(ct));

        edit.MapPost("/", async (CreateFlow body, ClaimsPrincipal me, IPipelyDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Name))
            {
                return Problems.Validation("name", "Name is required.");
            }

            var flow = Flow.Create(body.Name, UserId(me), clock.GetUtcNow());
            flow.SetTags(body.Tags ?? [], clock.GetUtcNow());
            db.Flows.Add(flow);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/flows/{flow.Id}", ToDetail(flow));
        });

        edit.MapPut("/{id:guid}", UpdateAsync);
        edit.MapPost("/{id:guid}/publish", PublishAsync);

        edit.MapPost("/{id:guid}/activate", (Guid id, IPipelyDbContext db, TimeProvider clock, CancellationToken ct) =>
            ChangeAsync(id, db, flow =>
            {
                if (flow.CurrentVersionId is null)
                {
                    return Problems.Conflict("Publish the flow before activating it.");
                }

                flow.Activate(clock.GetUtcNow());
                return null;
            }, ct));

        edit.MapPost("/{id:guid}/deactivate", (Guid id, IPipelyDbContext db, TimeProvider clock, CancellationToken ct) =>
            ChangeAsync(id, db, flow =>
            {
                flow.Deactivate(clock.GetUtcNow());
                return null;
            }, ct));

        edit.MapDelete("/{id:guid}", async (Guid id, IPipelyDbContext db, CancellationToken ct) =>
        {
            var deleted = await db.Flows.Where(f => f.Id == id).ExecuteDeleteAsync(ct);
            return deleted == 0 ? Problems.NotFound() : Results.NoContent();
        });

        return api;
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpdateFlow body, IPipelyDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Name))
        {
            return Problems.Validation("name", "Name is required.");
        }

        string? definitionJson = null;
        if (body.Definition is { } definition)
        {
            // Drafts may be incomplete, but they must at least have the definition's shape.
            try
            {
                definitionJson = FlowDefinition.Parse(definition.GetRawText()).ToJson();
            }
            catch (JsonException)
            {
                return Problems.Validation("definition", "Definition is not a valid flow graph.");
            }
        }

        if (await db.Flows.SingleOrDefaultAsync(f => f.Id == id, ct) is not { } flow)
        {
            return Problems.NotFound();
        }

        var now = clock.GetUtcNow();
        flow.Rename(body.Name, now);
        flow.SetTags(body.Tags ?? [], now);
        if (definitionJson is not null)
        {
            flow.SaveDraft(definitionJson, now);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDetail(flow));
    }

    private static async Task<IResult> PublishAsync(
        Guid id, ClaimsPrincipal me, IPipelyDbContext db, NodeRegistry registry, TimeProvider clock, CancellationToken ct)
    {
        if (await db.Flows.SingleOrDefaultAsync(f => f.Id == id, ct) is not { } flow)
        {
            return Problems.NotFound();
        }

        var definition = FlowDefinition.Parse(flow.DraftDefinitionJson);
        var errors = definition.Nodes
            .Where(n => !registry.Contains(n.Type))
            .Select(n => new FlowValidationError(n.Id, $"Unknown node type '{n.Type}' (missing plugin?)."))
            .Concat(definition.Validate(NodeTypes.IsTrigger))
            .Concat(InvalidSchedules(definition))
            .Concat(ParameterValidator.Validate(definition, registry))
            .ToList();
        if (errors.Count > 0)
        {
            return Problems.FromFlowValidation(errors);
        }

        var lastNumber = await db.FlowVersions.Where(v => v.FlowId == id).MaxAsync(v => (int?)v.Number, ct) ?? 0;
        var version = flow.Publish(lastNumber + 1, UserId(me), clock.GetUtcNow());
        db.FlowVersions.Add(version);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new FlowVersionDto(version.Id, version.Number, version.PublishedAt, version.PublishedBy));
    }

    private static async Task<IResult> ChangeAsync(Guid id, IPipelyDbContext db, Func<Flow, IResult?> change, CancellationToken ct)
    {
        if (await db.Flows.SingleOrDefaultAsync(f => f.Id == id, ct) is not { } flow)
        {
            return Problems.NotFound();
        }

        if (change(flow) is { } problem)
        {
            return problem;
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDetail(flow));
    }

    /// <summary>Schedules are checked at publish time so a bad cron never reaches the Worker.</summary>
    private static IEnumerable<FlowValidationError> InvalidSchedules(FlowDefinition definition) =>
        definition.Nodes
            .Where(n => n.Type == "trigger.cron")
            .Select(n => (n, p: TriggerLookup.Parameters(n)))
            .Select(x => CronSchedule.TryParse(x.p["cron"]?.ToString(), x.p["timeZone"]?.ToString(), out _, out var error)
                ? null
                : new FlowValidationError(x.n.Id, error!))
            .OfType<FlowValidationError>();

    private static FlowDetail ToDetail(Flow f) =>
        new(f.Id, f.Name, f.Tags, f.IsActive, f.CurrentVersionId, f.UpdatedAt, f.TriggerError, JsonElement.Parse(f.DraftDefinitionJson));

    private static Guid UserId(ClaimsPrincipal me) => Guid.Parse(me.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
