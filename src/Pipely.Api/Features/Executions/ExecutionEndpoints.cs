using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Pipely.Api.Common;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Domain.Executions;
using Pipely.Infrastructure.Identity;

namespace Pipely.Api.Features.Executions;

public sealed record RunFlow(JsonArray? Items);

public sealed record ExecutionSummary(
    Guid Id, Guid FlowId, Guid FlowVersionId, TriggerKind Trigger, ExecutionStatus Status,
    DateTimeOffset QueuedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, string? Error, Guid? ParentExecutionId);

public sealed record NodeRunDto(
    Guid Id, string NodeId, int Attempt, NodeRunStatus Status, JsonElement Input, JsonElement? Output,
    DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, string? Error);

public sealed record ExecutionDetail(ExecutionSummary Execution, IReadOnlyList<NodeRunDto> NodeRuns);

public sealed record LogEntryDto(long Id, string? NodeId, Domain.Executions.LogLevel Level, string Message, DateTimeOffset Timestamp);

public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int PageNumber, int PageSize);

public static class ExecutionEndpoints
{
    private const int MaxPageSize = 200;

    public static RouteGroupBuilder MapExecutions(this RouteGroupBuilder api)
    {
        api.MapPost("/flows/{id:guid}/run", RunAsync).WithTags("Executions").RequireAuthorization(Policies.Edit);

        var read = api.MapGroup("/executions").WithTags("Executions").RequireAuthorization(Policies.Read);
        var edit = api.MapGroup("/executions").WithTags("Executions").RequireAuthorization(Policies.Edit);

        read.MapGet("/", ListAsync);
        read.MapGet("/{id:guid}", GetAsync);
        read.MapGet("/{id:guid}/logs", LogsAsync);
        edit.MapPost("/{id:guid}/retry", RetryAsync);
        edit.MapPost("/{id:guid}/cancel", CancelAsync);
        return api;
    }

    private static async Task<IResult> RunAsync(
        Guid id, RunFlow? body, IPipelyDbContext db, IExecutionDispatcher dispatcher, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        if (await db.Flows.AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, ct) is not { } flow)
        {
            return Problems.NotFound();
        }

        if (flow.CurrentVersionId is not { } versionId)
        {
            return Problems.Conflict("Publish the flow before running it.");
        }

        var items = body?.Items ?? [];
        if (items.Any(i => i is not JsonObject))
        {
            return Problems.Validation("items", "Every item must be a JSON object.");
        }

        var execution = Execution.Queue(flow.Id, versionId, TriggerKind.Manual, clock.GetUtcNow(), triggerDataJson: items.ToJsonString());
        return await EnqueueAsync(execution, db, dispatcher, clock, logs, ct);
    }

    private static async Task<IResult> RetryAsync(
        Guid id, IPipelyDbContext db, IExecutionDispatcher dispatcher, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        if (await db.Executions.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct) is not { } failed)
        {
            return Problems.NotFound();
        }

        if (failed.Status != ExecutionStatus.Failed)
        {
            return Problems.Conflict("Only failed executions can be retried.");
        }

        // Same version and trigger data; the runner reuses the parent's succeeded nodes and resumes at the failure.
        var retry = Execution.Queue(failed.FlowId, failed.FlowVersionId, failed.Trigger, clock.GetUtcNow(), failed.Id, failed.TriggerDataJson);
        return await EnqueueAsync(retry, db, dispatcher, clock, logs, ct);
    }

    private static async Task<IResult> EnqueueAsync(
        Execution execution, IPipelyDbContext db, IExecutionDispatcher dispatcher, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        db.Executions.Add(execution);
        await db.SaveChangesAsync(ct);

        try
        {
            await dispatcher.EnqueueAsync(new ExecutionRequested(execution.Id), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logs.CreateLogger(typeof(ExecutionEndpoints)).LogWarning(ex, "Could not enqueue execution {ExecutionId}", execution.Id);
            execution.Fail("The execution queue is unavailable.", clock.GetUtcNow());
            await db.SaveChangesAsync(CancellationToken.None);
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Execution queue unavailable.");
        }

        return Results.Accepted($"/api/v1/executions/{execution.Id}", ToSummary(execution));
    }

    private static async Task<IResult> CancelAsync(
        Guid id, IPipelyDbContext db, IExecutionDispatcher dispatcher, TimeProvider clock, CancellationToken ct)
    {
        if (await db.Executions.SingleOrDefaultAsync(e => e.Id == id, ct) is not { } execution)
        {
            return Problems.NotFound();
        }

        switch (execution.Status)
        {
            case ExecutionStatus.Queued:
                // Not picked up yet: the worker will see it finished and drop the message.
                execution.Cancel(clock.GetUtcNow());
                await db.SaveChangesAsync(ct);
                return Results.Ok(ToSummary(execution));
            case ExecutionStatus.Running:
                await dispatcher.CancelAsync(new CancelExecution(execution.Id), ct);
                return Results.Accepted($"/api/v1/executions/{execution.Id}", ToSummary(execution));
            default:
                return Problems.Conflict($"Execution already finished with status {execution.Status}.");
        }
    }

    private static async Task<Page<ExecutionSummary>> ListAsync(
        IPipelyDbContext db,
        CancellationToken ct,
        Guid? flowId = null,
        ExecutionStatus? status = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        int page = 1,
        int pageSize = 50)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = db.Executions.AsNoTracking();
        query = flowId is { } f ? query.Where(e => e.FlowId == f) : query;
        query = status is { } s ? query.Where(e => e.Status == s) : query;
        query = from is { } start ? query.Where(e => e.QueuedAt >= start) : query;
        query = to is { } end ? query.Where(e => e.QueuedAt < end) : query;

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(e => e.QueuedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new Page<ExecutionSummary>([.. items.Select(ToSummary)], total, page, pageSize);
    }

    private static async Task<IResult> GetAsync(Guid id, IPipelyDbContext db, CancellationToken ct)
    {
        if (await db.Executions.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct) is not { } execution)
        {
            return Problems.NotFound();
        }

        var runs = await db.NodeRuns.AsNoTracking().Where(r => r.ExecutionId == id).OrderBy(r => r.StartedAt).ToListAsync(ct);
        return Results.Ok(new ExecutionDetail(ToSummary(execution), [.. runs.Select(ToDto)]));
    }

    private static async Task<IResult> LogsAsync(Guid id, IPipelyDbContext db, CancellationToken ct, long afterId = 0, int limit = 500)
    {
        if (!await db.Executions.AnyAsync(e => e.Id == id, ct))
        {
            return Problems.NotFound();
        }

        var logs = await db.LogEntries.AsNoTracking()
            .Where(l => l.ExecutionId == id && l.Id > afterId)
            .OrderBy(l => l.Id)
            .Take(Math.Clamp(limit, 1, 1000))
            .Select(l => new LogEntryDto(l.Id, l.NodeId, l.Level, l.Message, l.Timestamp))
            .ToListAsync(ct);
        return Results.Ok(logs);
    }

    private static ExecutionSummary ToSummary(Execution e) =>
        new(e.Id, e.FlowId, e.FlowVersionId, e.Trigger, e.Status, e.QueuedAt, e.StartedAt, e.FinishedAt, e.Error, e.ParentExecutionId);

    private static NodeRunDto ToDto(NodeRun r) =>
        new(r.Id, r.NodeId, r.Attempt, r.Status, JsonElement.Parse(r.InputJson),
            r.OutputJson is null ? null : JsonElement.Parse(r.OutputJson), r.StartedAt, r.FinishedAt, r.Error);
}
