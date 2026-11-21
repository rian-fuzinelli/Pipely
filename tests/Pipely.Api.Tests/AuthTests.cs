using System.Net;
using System.Net.Http.Json;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests;

public sealed class AuthTests : IDisposable
{
    private readonly PipelyApiFactory _factory = new();

    [Fact]
    public async Task Health_IsAnonymousAndHealthy()
    {
        using var client = _factory.NewClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutLogin_Returns401()
    {
        using var client = _factory.NewClient();

        var response = await client.GetAsync("/api/v1/flows", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Setup_CreatesAdminOnlyOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        using var anonymous = _factory.NewClient();

        Assert.True((await anonymous.GetFromJsonAsync<StatusDto>("/api/v1/auth/setup", ct))!.Required);

        using var admin = await _factory.AdminAsync();
        var me = await admin.GetFromJsonAsync<MeDto>("/api/v1/auth/me", ct);
        var second = await anonymous.PostAsJsonAsync("/api/v1/auth/setup", new { email = "x@pipely.test", password = "Passw0rd!" }, ct);

        Assert.Equal(nameof(Role.Admin), me!.Role);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.False((await anonymous.GetFromJsonAsync<StatusDto>("/api/v1/auth/setup", ct))!.Required);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        var ct = TestContext.Current.CancellationToken;
        (await _factory.AdminAsync()).Dispose();
        using var client = _factory.NewClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = PipelyApiFactory.AdminEmail, password = "nope-nope" }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Users_AreAdminOnly_AndEmailIsUnique()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        using var admin = await _factory.AdminAsync();

        var forbidden = await editor.GetAsync("/api/v1/users", ct);
        var duplicate = await admin.PostAsJsonAsync(
            "/api/v1/users", new { email = PipelyApiFactory.AdminEmail, password = "Passw0rd!", role = "Viewer" }, ct);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }

    public void Dispose() => _factory.Dispose();

    private sealed record StatusDto(bool Required);

    private sealed record MeDto(Guid Id, string Email, string Role);
}
