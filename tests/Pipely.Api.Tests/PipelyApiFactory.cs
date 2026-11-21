using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests;

/// <summary>Boots the real API against a throwaway SQLite file.</summary>
public sealed class PipelyApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"pipely-api-{Guid.NewGuid():N}.db");

    public const string AdminEmail = "admin@pipely.test";
    public const string Password = "Passw0rd!";

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Pipely", $"Data Source={_dbPath};Pooling=False");

    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    public async Task<HttpClient> AdminAsync()
    {
        var client = NewClient();
        var setup = await client.PostAsJsonAsync("/api/v1/auth/setup", new { email = AdminEmail, password = Password });
        if (!setup.IsSuccessStatusCode)
        {
            (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = AdminEmail, password = Password })).EnsureSuccessStatusCode();
        }

        return client;
    }

    public async Task<HttpClient> UserAsync(Role role)
    {
        using var admin = await AdminAsync();
        var email = $"{role}-{Guid.NewGuid():N}@pipely.test".ToLowerInvariant();
        (await admin.PostAsJsonAsync("/api/v1/users", new { email, password = Password, role })).EnsureSuccessStatusCode();

        var client = NewClient();
        (await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password })).EnsureSuccessStatusCode();
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(_dbPath + suffix);
        }
    }
}
