using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Pipely.Nodes.Actions;
using static Pipely.Nodes.Tests.NodeHarness;

namespace Pipely.Nodes.Tests;

public sealed class HttpRequestNodeTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request, body));
            return respond(request);
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task SendsOneRequestPerItem_WithQueryHeadersJsonBodyAndBearer()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, """{"ok":true}"""));
        var parameters = new
        {
            method = "POST",
            url = "https://api.test/users/{{ $json.id }}",
            query = new { page = "1", q = "a b" },
            headers = new { X_Trace = "t-{{ $json.id }}" },
            body = new { name = "{{ $json.name }}" },
        };

        var result = await RunAsync(
            new HttpRequestNode(new Factory(handler)),
            Context(parameters, [Item(new { id = 1, name = "Ana" }), Item(new { id = 2, name = "Bia" })], new JsonObject { ["token"] = "tkn" }));

        Assert.Equal(2, handler.Requests.Count);
        var (request, body) = handler.Requests[1];
        Assert.Equal("https://api.test/users/2?page=1&q=a%20b", request.RequestUri!.AbsoluteUri);
        Assert.Equal("t-2", request.Headers.GetValues("X_Trace").Single());
        Assert.Equal("Bearer tkn", request.Headers.Authorization!.ToString());
        Assert.Equal("""{"name":"Bia"}""", body);
        Assert.True(result.Outputs["main"][0]["body"]!["ok"]!.GetValue<bool>());
        Assert.Equal(200, result.Outputs["main"][0]["status"]!.GetValue<int>());
    }

    [Fact]
    public async Task ErrorStatus_FailsByDefault_OrIsReturnedWhenDisabled()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.InternalServerError, """{"error":"x"}"""));
        var node = new HttpRequestNode(new Factory(handler));

        await Assert.ThrowsAsync<HttpRequestException>(() => RunAsync(node, Context(new { url = "https://api.test/" })));
        var lenient = await RunAsync(node, Context(new { url = "https://api.test/", failOnErrorStatus = false }));

        Assert.Equal(500, lenient.Outputs["main"][0]["status"]!.GetValue<int>());
    }

    [Fact]
    public async Task BasicAndHeaderCredentials_AreApplied_TextBodyKeptAsString()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("plain") });
        var node = new HttpRequestNode(new Factory(handler));

        var result = await RunAsync(node, Context(new { url = "https://api.test/" }, credential: new JsonObject { ["username"] = "u", ["password"] = "p" }));
        await RunAsync(node, Context(new { url = "https://api.test/" }, credential: new JsonObject { ["name"] = "X-Api-Key", ["value"] = "k" }));

        Assert.Equal("Basic dTpw", handler.Requests[0].Request.Headers.Authorization!.ToString());
        Assert.Equal("k", handler.Requests[1].Request.Headers.GetValues("X-Api-Key").Single());
        Assert.Equal("plain", result.Outputs["main"][0]["body"]!.GetValue<string>());
    }

    [Fact]
    public async Task OversizedBody_IsTruncatedWithWarning()
    {
        var big = new string('a', 10 * 1024 * 1024 + 10);
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(big) });
        var logger = new TestLogger();

        var result = await RunAsync(new HttpRequestNode(new Factory(handler)), Context(new { url = "https://api.test/" }, logger: logger));

        Assert.Equal(10 * 1024 * 1024, result.Outputs["main"][0]["body"]!.GetValue<string>().Length);
        Assert.Contains(logger.Lines, l => l.Contains("truncated", StringComparison.Ordinal));
    }
}
