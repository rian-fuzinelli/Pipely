using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests.EndToEnd;

public sealed class WebhookTriggerTests(RabbitMqFixture rabbit) : IClassFixture<RabbitMqFixture>, IAsyncDisposable
{
    private readonly PipelyStack _stack = new(rabbit.ConnectionString);

    private static async Task<Guid> CreateWebhookFlowAsync(HttpClient editor, object parameters, bool activate = true)
    {
        var ct = TestContext.Current.CancellationToken;
        var created = await editor.PostAsJsonAsync("/api/v1/flows", new { name = "hook" }, ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var definition = new
        {
            nodes = new[] { new { id = "w", type = "trigger.webhook", name = "Hook", typeVersion = 1, position = new { x = 0, y = 0 }, parameters } },
            edges = Array.Empty<object>(),
        };
        (await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "hook", definition }, ct)).EnsureSuccessStatusCode();
        (await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct)).EnsureSuccessStatusCode();
        if (activate)
        {
            (await editor.PostAsync($"/api/v1/flows/{id}/activate", null, ct)).EnsureSuccessStatusCode();
        }

        return id;
    }

    [Fact]
    public async Task Post_StartsExecution_WithBodyQueryAndHeaders_HidingSecrets()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _stack.Api.UserAsync(Role.Editor);
        var flowId = await CreateWebhookFlowAsync(editor, new { path = "orders/new", token = "s3cret" });
        using var anonymous = _stack.Api.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/hooks/{flowId}/orders/new?source=shop")
        {
            Content = JsonContent.Create(new { orderId = 42 }),
        };
        request.Headers.Add("X-Pipely-Token", "s3cret");
        request.Headers.Add("X-Custom", "yes");
        var response = await anonymous.SendAsync(request, ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var executionId = (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var detail = await editor.GetFromJsonAsync<JsonElement>($"/api/v1/executions/{executionId}", ct);
        Assert.Equal("Webhook", detail.GetProperty("execution").GetProperty("trigger").GetString());

        using var scope = _stack.Api.Services.CreateScope();
        var execution = await scope.ServiceProvider.GetRequiredService<Pipely.Infrastructure.Persistence.PipelyDbContext>().Executions.FindAsync([executionId], ct);
        var item = JsonDocument.Parse(execution!.TriggerDataJson).RootElement[0];
        Assert.Equal(42, item.GetProperty("body").GetProperty("orderId").GetInt32());
        Assert.Equal("shop", item.GetProperty("query").GetProperty("source").GetString());
        Assert.Equal("yes", item.GetProperty("headers").GetProperty("x-custom").GetString());
        Assert.False(item.GetProperty("headers").TryGetProperty("x-pipely-token", out _));
    }

    [Fact]
    public async Task WrongToken401_WrongPathOrInactive404_WrongMethod405()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _stack.Api.UserAsync(Role.Editor);
        var secured = await CreateWebhookFlowAsync(editor, new { path = "in", token = "s3cret" });
        var inactive = await CreateWebhookFlowAsync(editor, new { }, activate: false);
        using var anonymous = _stack.Api.CreateClient();

        var noToken = await anonymous.PostAsync($"/hooks/{secured}/in", null, ct);
        var wrongPath = await anonymous.PostAsync($"/hooks/{secured}/other", null, ct);
        var notActive = await anonymous.PostAsync($"/hooks/{inactive}/default", null, ct);
        var unknown = await anonymous.PostAsync($"/hooks/{Guid.NewGuid()}/default", null, ct);
        var get = await anonymous.GetAsync($"/hooks/{secured}/in", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongPath.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notActive.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
    }

    [Fact]
    public async Task BodyOver10Mb_WithoutContentLength_Is413()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _stack.Api.UserAsync(Role.Editor);
        var flowId = await CreateWebhookFlowAsync(editor, new { path = "big" });
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/hooks/{flowId}/big")
        {
            Content = new StreamContent(new MemoryStream(new byte[(10 * 1024 * 1024) + 1])),
        };
        request.Content.Headers.ContentLength = null;
        request.Headers.TransferEncodingChunked = true;

        var response = await _stack.Api.CreateClient().SendAsync(request, ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    public ValueTask DisposeAsync() => _stack.DisposeAsync();
}

public sealed class WebhookTriggerWithoutBrokerTests : IDisposable
{
    private readonly PipelyApiFactory _factory = new();

    [Fact]
    public async Task QueueDown_Returns503()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var created = await editor.PostAsJsonAsync("/api/v1/flows", new { name = "hook" }, ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var definition = new
        {
            nodes = new[] { new { id = "w", type = "trigger.webhook", name = "Hook", typeVersion = 1, position = new { x = 0, y = 0 } } },
            edges = Array.Empty<object>(),
        };
        await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "hook", definition }, ct);
        await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct);
        await editor.PostAsync($"/api/v1/flows/{id}/activate", null, ct);

        var response = await _factory.CreateClient().PostAsJsonAsync($"/hooks/{id}/default", new { a = 1 }, ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    public void Dispose() => _factory.Dispose();
}
