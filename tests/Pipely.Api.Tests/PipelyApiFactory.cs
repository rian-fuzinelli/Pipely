using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests;

/// <summary>
/// Boots the real API against a throwaway SQLite file. Without a broker it points at a closed port,
/// so anything that needs RabbitMQ fails fast (503) instead of hanging.
/// </summary>
public sealed class PipelyApiFactory(string? rabbitConnectionString = null, string? pluginsPath = null) : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"pipely-api-{Guid.NewGuid():N}.db");

    public const string AdminEmail = "admin@pipely.test";
    public const string Password = "Passw0rd!";

    public string ConnectionString => $"Data Source={_dbPath};Pooling=False;Default Timeout=5";

    /// <summary>Extra configuration. Rate limits are lifted by default: tests sign in far more often than people do.</summary>
    public Dictionary<string, string> Settings { get; } = new()
    {
        ["RateLimits:AuthPerMinute"] = "100000",
        ["RateLimits:WebhooksPerMinute"] = "100000",
    };

    public string RabbitConnectionString { get; } = rabbitConnectionString ?? "amqp://guest:guest@127.0.0.1:1";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Pipely", ConnectionString);
        builder.UseSetting("RabbitMq:ConnectionString", RabbitConnectionString);
        builder.UseSetting("Plugins:Path", pluginsPath ?? Path.Combine(Path.GetTempPath(), "pipely-no-plugins"));
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }
    }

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
