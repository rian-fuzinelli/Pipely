using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests;

public sealed class ScheduleTests : IDisposable
{
    private readonly PipelyApiFactory _factory = new();

    [Fact]
    public async Task List_ShowsNextRuns_ForActiveSchedules_AndPauseResumeToggles()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var created = await editor.PostAsJsonAsync("/api/v1/flows", new { name = "Every 15" }, ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var definition = new
        {
            nodes = new[] { new { id = "c", type = "trigger.cron", name = "C", typeVersion = 1, position = new { x = 0, y = 0 }, parameters = new { cron = "*/15 * * * *", timeZone = "UTC" } } },
            edges = Array.Empty<object>(),
        };
        await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "Every 15", definition }, ct);
        await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct);

        var resumed = await editor.PostAsync($"/api/v1/schedules/{id}/resume", null, ct);
        var active = (await editor.GetFromJsonAsync<JsonElement[]>("/api/v1/schedules", ct))!.Single();
        await editor.PostAsync($"/api/v1/schedules/{id}/pause", null, ct);
        var paused = (await editor.GetFromJsonAsync<JsonElement[]>("/api/v1/schedules", ct))!.Single();

        Assert.Equal(HttpStatusCode.NoContent, resumed.StatusCode);
        Assert.True(active.GetProperty("isActive").GetBoolean());
        var runs = active.GetProperty("nextRuns").EnumerateArray().Select(r => r.GetDateTimeOffset()).ToList();
        Assert.Equal(5, runs.Count);
        Assert.All(runs, r => Assert.Equal(0, r.Minute % 15));
        Assert.False(paused.GetProperty("isActive").GetBoolean());
        Assert.Empty(paused.GetProperty("nextRuns").EnumerateArray());
    }

    [Fact]
    public async Task Settings_AreAdminOnly_AndValidated()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = await _factory.AdminAsync();
        using var editor = await _factory.UserAsync(Role.Editor);

        var defaults = await admin.GetFromJsonAsync<JsonElement>("/api/v1/settings", ct);
        var updated = await admin.PutAsJsonAsync("/api/v1/settings", new { retentionDays = 7 }, ct);
        var invalid = await admin.PutAsJsonAsync("/api/v1/settings", new { retentionDays = 0 }, ct);
        var forbidden = await editor.GetAsync("/api/v1/settings", ct);
        var now = await admin.GetFromJsonAsync<JsonElement>("/api/v1/settings", ct);

        Assert.Equal(30, defaults.GetProperty("retentionDays").GetInt32());
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(7, now.GetProperty("retentionDays").GetInt32());
    }

    public void Dispose() => _factory.Dispose();
}
