using System.Text.Json.Nodes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Pipely.Application.Abstractions;

namespace Pipely.Infrastructure.Credentials;

/// <summary>
/// Encrypts credential payloads with ASP.NET Data Protection. API and Worker share the key ring
/// (same application name and key directory), so either can decrypt what the other stored.
/// </summary>
public sealed class CredentialProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("Pipely.Credentials.v1");

    public string Protect(JsonObject data) => _protector.Protect(data.ToJsonString());

    public JsonObject Unprotect(string encrypted) =>
        JsonNode.Parse(_protector.Unprotect(encrypted))?.AsObject() ?? [];
}

internal sealed class DataProtectionCredentialVault(IPipelyDbContext db, CredentialProtector protector) : ICredentialVault
{
    public async Task<JsonObject?> GetAsync(Guid credentialId, CancellationToken cancellationToken = default)
    {
        var encrypted = await db.Credentials.AsNoTracking()
            .Where(c => c.Id == credentialId)
            .Select(c => c.EncryptedData)
            .SingleOrDefaultAsync(cancellationToken);

        return encrypted is null ? null : protector.Unprotect(encrypted);
    }
}
