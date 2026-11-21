using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pipely.Application.Abstractions;
using Pipely.Domain.Users;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Api.Tests;

public sealed class CredentialTests : IDisposable
{
    private const string Secret = "xoxb-super-secret-token";
    private readonly PipelyApiFactory _factory = new();

    [Fact]
    public async Task Secret_IsEncryptedAtRest_AndNeverReturned_ButVaultDecryptsIt()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);

        var created = await editor.PostAsJsonAsync("/api/v1/credentials", new { name = "Slack", type = "slackWebhook", data = new { token = Secret } }, ct);
        var createdBody = await created.Content.ReadAsStringAsync(ct);
        var listBody = await editor.GetStringAsync("/api/v1/credentials", ct);
        var id = JsonDocument.Parse(createdBody).RootElement.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.DoesNotContain(Secret, createdBody, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, listBody, StringComparison.Ordinal);
        Assert.Contains("\"token\"", listBody, StringComparison.Ordinal); // field names only

        using var scope = _factory.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<PipelyDbContext>().Credentials.SingleAsync(c => c.Id == id, ct);
        var decrypted = await scope.ServiceProvider.GetRequiredService<ICredentialVault>().GetAsync(id, ct);

        Assert.DoesNotContain(Secret, stored.EncryptedData, StringComparison.Ordinal);
        Assert.Equal(Secret, decrypted!["token"]!.GetValue<string>());
    }

    [Fact]
    public async Task Update_WithoutData_KeepsSecret()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var id = await CreateAsync(editor, "Api", ct);

        var renamed = await editor.PutAsJsonAsync($"/api/v1/credentials/{id}", new { name = "Api v2" }, ct);

        using var scope = _factory.Services.CreateScope();
        var decrypted = await scope.ServiceProvider.GetRequiredService<ICredentialVault>().GetAsync(id, ct);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(Secret, decrypted!["token"]!.GetValue<string>());
    }

    [Fact]
    public async Task Delete_InUse_Returns409NamingTheFlow_OtherwiseDeletes()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var used = await CreateAsync(editor, "Used", ct);
        var unused = await CreateAsync(editor, "Unused", ct);

        var flow = await editor.PostAsJsonAsync("/api/v1/flows", new { name = "Notifier" }, ct);
        var flowId = (await flow.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var definition = new
        {
            nodes = new[] { new { id = "t", type = "trigger.manual", name = "T", typeVersion = 1, position = new { x = 0, y = 0 }, credentialId = used } },
            edges = Array.Empty<object>(),
        };
        await editor.PutAsJsonAsync($"/api/v1/flows/{flowId}", new { name = "Notifier", definition }, ct);

        var blocked = await editor.DeleteAsync($"/api/v1/credentials/{used}", ct);
        var deleted = await editor.DeleteAsync($"/api/v1/credentials/{unused}", ct);

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("Notifier", await blocked.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Viewer_CanListButNotCreate_AndNamesAreUnique()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        using var viewer = await _factory.UserAsync(Role.Viewer);
        await CreateAsync(editor, "Dup", ct);

        var duplicate = await editor.PostAsJsonAsync("/api/v1/credentials", new { name = "Dup", type = "x", data = new { a = "b" } }, ct);
        var forbidden = await viewer.PostAsJsonAsync("/api/v1/credentials", new { name = "V", type = "x", data = new { a = "b" } }, ct);
        var list = await viewer.GetAsync("/api/v1/credentials", ct);

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    }

    private static async Task<Guid> CreateAsync(HttpClient client, string name, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync("/api/v1/credentials", new { name, type = "bearer", data = new { token = Secret } }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
    }

    public void Dispose() => _factory.Dispose();
}
