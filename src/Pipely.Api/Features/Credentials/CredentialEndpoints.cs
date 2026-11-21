using System.Security.Claims;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Pipely.Api.Common;
using Pipely.Application.Abstractions;
using Pipely.Domain.Credentials;
using Pipely.Infrastructure.Credentials;
using Pipely.Infrastructure.Identity;

namespace Pipely.Api.Features.Credentials;

/// <summary>Never carries the secret: the API only ever writes credential data, it never returns it.</summary>
public sealed record CredentialDto(Guid Id, string Name, string Type, IReadOnlyList<string> Fields);

public sealed record CreateCredential(string Name, string Type, JsonObject Data);

/// <summary>Omit <see cref="Data"/> to rename without re-entering the secret.</summary>
public sealed record UpdateCredential(string Name, JsonObject? Data);

public static class CredentialEndpoints
{
    public static RouteGroupBuilder MapCredentials(this RouteGroupBuilder api)
    {
        var read = api.MapGroup("/credentials").WithTags("Credentials").RequireAuthorization(Policies.Read);
        var edit = api.MapGroup("/credentials").WithTags("Credentials").RequireAuthorization(Policies.Edit);

        read.MapGet("/", async (IPipelyDbContext db, CredentialProtector protector, CancellationToken ct) =>
            (await db.Credentials.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct)).Select(c => ToDto(c, protector)));

        edit.MapPost("/", async (CreateCredential body, ClaimsPrincipal me, IPipelyDbContext db, CredentialProtector protector, CancellationToken ct) =>
        {
            if (Validate(body.Name, body.Data) is { } invalid)
            {
                return invalid;
            }

            if (string.IsNullOrWhiteSpace(body.Type))
            {
                return Problems.Validation("type", "Type is required.");
            }

            if (await db.Credentials.AnyAsync(c => c.Name == body.Name.Trim(), ct))
            {
                return Problems.Conflict("A credential with this name already exists.");
            }

            var userId = Guid.Parse(me.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var credential = Credential.Create(body.Name, body.Type, protector.Protect(body.Data), userId);
            db.Credentials.Add(credential);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/credentials/{credential.Id}", ToDto(credential, protector));
        });

        edit.MapPut("/{id:guid}", async (Guid id, UpdateCredential body, IPipelyDbContext db, CredentialProtector protector, CancellationToken ct) =>
        {
            if (Validate(body.Name, body.Data ?? new JsonObject { ["_"] = "keep" }) is { } invalid)
            {
                return invalid;
            }

            if (await db.Credentials.SingleOrDefaultAsync(c => c.Id == id, ct) is not { } credential)
            {
                return Problems.NotFound();
            }

            credential.Update(body.Name, body.Data is null ? credential.EncryptedData : protector.Protect(body.Data));
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(credential, protector));
        });

        edit.MapDelete("/{id:guid}", async (Guid id, IPipelyDbContext db, CancellationToken ct) =>
        {
            if (!await db.Credentials.AnyAsync(c => c.Id == id, ct))
            {
                return Problems.NotFound();
            }

            var usedBy = await FlowsUsingAsync(db, id, ct);
            if (usedBy.Count > 0)
            {
                return Problems.Conflict($"Credential is used by: {string.Join(", ", usedBy)}.");
            }

            await db.Credentials.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });

        return api;
    }

    /// <summary>Flows whose draft or published current version references the credential.</summary>
    private static async Task<List<string>> FlowsUsingAsync(IPipelyDbContext db, Guid credentialId, CancellationToken ct)
    {
        var needle = credentialId.ToString();
        var draft = db.Flows.Where(f => f.DraftDefinitionJson.Contains(needle)).Select(f => f.Name);
        var published = db.Flows
            .Join(db.FlowVersions, f => f.CurrentVersionId, v => v.Id, (f, v) => new { f.Name, v.DefinitionJson })
            .Where(x => x.DefinitionJson.Contains(needle))
            .Select(x => x.Name);

        return await draft.Union(published).OrderBy(n => n).ToListAsync(ct);
    }

    private static IResult? Validate(string name, JsonObject data)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Problems.Validation("name", "Name is required.");
        }

        return data.Count == 0 ? Problems.Validation("data", "Credential data cannot be empty.") : null;
    }

    /// <summary>Field names help the editor show which keys exist; values are never exposed.</summary>
    private static CredentialDto ToDto(Credential c, CredentialProtector protector) =>
        new(c.Id, c.Name, c.Type, [.. protector.Unprotect(c.EncryptedData).Select(kv => kv.Key)]);
}
