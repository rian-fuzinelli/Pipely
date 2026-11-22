using System.Net;
using System.Net.Http.Json;

namespace Pipely.Api.Tests;

public sealed class HardeningTests
{
    private static PipelyApiFactory Factory(params (string Key, string Value)[] settings)
    {
        var factory = new PipelyApiFactory();
        foreach (var (key, value) in settings)
        {
            factory.Settings[key] = value;
        }

        return factory;
    }

    [Fact]
    public async Task Login_IsRateLimitedPerClient()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = Factory(("RateLimits:AuthPerMinute", "3"));
        using var client = factory.NewClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "x@pipely.test", password = "wrong" }, ct);
            statuses.Add(response.StatusCode);
        }

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, statuses[..3]);
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[3]);
    }

    [Fact]
    public async Task Webhooks_AreRateLimitedPerClient()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = Factory(("RateLimits:WebhooksPerMinute", "2"));
        using var client = factory.NewClient();
        var url = $"/hooks/{Guid.NewGuid()}/anything";

        var first = await client.PostAsJsonAsync(url, new { }, ct);
        await client.PostAsJsonAsync(url, new { }, ct);
        var third = await client.PostAsJsonAsync(url, new { }, ct);

        Assert.Equal(HttpStatusCode.NotFound, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task AuthCookie_IsSecure_OnlyWhenATrustedProxyReportsHttps(bool forwardedHeadersEnabled, bool expectSecure)
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = Factory(("ForwardedHeaders:Enabled", forwardedHeadersEnabled.ToString()));
        using var client = factory.NewClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/setup")
        {
            Content = JsonContent.Create(new { email = PipelyApiFactory.AdminEmail, password = PipelyApiFactory.Password }),
        };
        request.Headers.Add("X-Forwarded-Proto", "https");

        var response = await client.SendAsync(request, ct);

        response.EnsureSuccessStatusCode();
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("pipely.auth=", StringComparison.Ordinal));
        Assert.Equal(expectSecure, cookie.Contains("secure", StringComparison.OrdinalIgnoreCase));
    }
}
