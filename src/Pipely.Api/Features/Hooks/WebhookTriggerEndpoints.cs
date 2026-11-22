using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pipely.Api.Common;
using Pipely.Api.Features.Executions;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Application.Flows;
using Pipely.Domain.Executions;

namespace Pipely.Api.Features.Hooks;

/// <summary>
/// Public entry point for <c>trigger.webhook</c> flows: <c>/hooks/{flowId}/{path}</c>. Answers 202 with the execution id.
/// Unknown or inactive flows and wrong paths are 404; a configured token must match <c>X-Pipely-Token</c> or it is 401.
/// </summary>
public static class WebhookTriggerEndpoints
{
    public const string TokenHeader = "X-Pipely-Token";
    private const int MaxBodyBytes = 10 * 1024 * 1024;

    private static readonly HashSet<string> HiddenHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "Cookie", TokenHeader,
    };

    public static IEndpointRouteBuilder MapWebhookTriggers(this IEndpointRouteBuilder app)
    {
        app.MapMethods("/hooks/{flowId:guid}/{**path}", ["GET", "POST"], HandleAsync)
            .AllowAnonymous()
            .WithTags("Webhooks")
            .RequireRateLimiting(Hosting.Hardening.WebhooksPolicy)
            .DisableAntiforgery();
        return app;
    }

    private static async Task<IResult> HandleAsync(
        Guid flowId, string? path, HttpRequest request, IPipelyDbContext db, ExecutionStarter starter, CancellationToken ct)
    {
        var trigger = (await TriggerLookup.FindAsync(db, "trigger.webhook", ct)).FirstOrDefault(t => t.FlowId == flowId);
        var expectedPath = trigger?.Parameters["path"]?.ToString() is { Length: > 0 } p ? p.Trim('/') : "default";
        if (trigger is null || !string.Equals(expectedPath, (path ?? "default").Trim('/'), StringComparison.Ordinal))
        {
            return Problems.NotFound();
        }

        var method = trigger.Parameters["method"]?.ToString() ?? "POST";
        if (!string.Equals(method, request.Method, StringComparison.OrdinalIgnoreCase))
        {
            return Results.Problem(statusCode: StatusCodes.Status405MethodNotAllowed, title: $"This webhook accepts {method}.");
        }

        if (trigger.Parameters["token"]?.ToString() is { Length: > 0 } token && !TokenMatches(token, request.Headers[TokenHeader]))
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized.");
        }

        if (request.ContentLength > MaxBodyBytes)
        {
            return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Body is larger than 10 MB.");
        }

        var item = new JsonObject
        {
            ["method"] = request.Method,
            ["query"] = new JsonObject(request.Query.Select(q => KeyValuePair.Create(q.Key, (JsonNode?)JsonValue.Create(q.Value.ToString())))),
            ["headers"] = new JsonObject(request.Headers
                .Where(h => !HiddenHeaders.Contains(h.Key))
                .Select(h => KeyValuePair.Create(h.Key.ToLowerInvariant(), (JsonNode?)JsonValue.Create(h.Value.ToString())))),
            ["body"] = await ReadBodyAsync(request, ct),
        };

        var result = await starter.StartAsync(trigger.FlowId, trigger.FlowVersionId, TriggerKind.Webhook, [item], cancellationToken: ct);
        return ExecutionEndpoints.ToResult(result);
    }

    private static async Task<JsonNode?> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is 0 || HttpMethods.IsGet(request.Method))
        {
            return null;
        }

        using var reader = new StreamReader(request.Body, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(ct);
        if (text.Length == 0)
        {
            return null;
        }

        if (request.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true)
        {
            try
            {
                return JsonNode.Parse(text);
            }
            catch (JsonException)
            {
                // Keep it as text: the flow can still inspect it.
            }
        }

        return JsonValue.Create(text);
    }

    private static bool TokenMatches(string expected, string? actual) =>
        actual is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
}
