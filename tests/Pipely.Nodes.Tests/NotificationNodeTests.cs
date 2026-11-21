using System.Net;
using System.Text.Json.Nodes;
using Pipely.Nodes.Notifications;
using static Pipely.Nodes.Tests.NodeHarness;

namespace Pipely.Nodes.Tests;

public sealed class NotificationNodeTests
{
    private sealed class Recorder(HttpStatusCode status = HttpStatusCode.NoContent) : HttpMessageHandler, IHttpClientFactory
    {
        public List<(Uri Url, JsonNode? Body)> Posts { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Posts.Add((request.RequestUri!, JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))));
            return new HttpResponseMessage(status);
        }
    }

    private sealed class FakeMail : IMailSender
    {
        public List<(SmtpSettings Smtp, EmailMessage Message)> Sent { get; } = [];

        public Task SendAsync(SmtpSettings settings, EmailMessage message, CancellationToken cancellationToken)
        {
            Sent.Add((settings, message));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Discord_PostsContentPerItem_UsingCredentialUrl()
    {
        var http = new Recorder();
        var credential = new JsonObject { ["url"] = "https://discord.test/api/webhooks/1/secret" };

        var result = await RunAsync(
            new DiscordNode(http),
            Context(new { message = "New file: {{ $json.name }}", username = "Pipely" }, [Item(new { name = "a.csv" }), Item(new { name = "b.csv" })], credential));

        Assert.Equal(2, http.Posts.Count);
        Assert.Equal("https://discord.test/api/webhooks/1/secret", http.Posts[0].Url.ToString());
        Assert.Equal("New file: b.csv", http.Posts[1].Body!["content"]!.GetValue<string>());
        Assert.Equal("Pipely", http.Posts[1].Body!["username"]!.GetValue<string>());
        Assert.Equal(2, result.Outputs["main"].Count); // items pass through
    }

    [Fact]
    public async Task Slack_PostsText_AndFailureDoesNotLeakUrl()
    {
        var failing = new Recorder(HttpStatusCode.Forbidden);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            RunAsync(new SlackNode(failing), Context(new { url = "https://hooks.slack.test/T/B/secret", message = "hi" })));

        Assert.Equal("hi", failing.Posts[0].Body!["text"]!.GetValue<string>());
        Assert.DoesNotContain("secret", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OutgoingWebhook_SendsItemByDefault_OrCustomBody()
    {
        var http = new Recorder();

        await RunAsync(new WebhookNotificationNode(http), Context(new { url = "https://svc.test/in" }, [Item(new { id = 1 })]));
        await RunAsync(new WebhookNotificationNode(http), Context(new { url = "https://svc.test/in", body = new { ok = "{{ $json.id }}" } }, [Item(new { id = 2 })]));

        Assert.Equal(1, http.Posts[0].Body!["id"]!.GetValue<int>());
        Assert.Equal(2, http.Posts[1].Body!["ok"]!.GetValue<int>());
    }

    [Fact]
    public async Task Email_UsesSmtpCredential_AndSplitsRecipients()
    {
        var mail = new FakeMail();
        var smtp = new JsonObject { ["host"] = "smtp.test", ["port"] = 2525, ["from"] = "bot@pipely.test", ["username"] = "u", ["password"] = "p" };

        await RunAsync(new EmailNode(mail), Context(new { to = "a@x.test; b@x.test", subject = "Status {{ $json.status }}", body = "<b>down</b>", html = true }, [Item(new { status = 500 })], smtp));

        var (settings, message) = Assert.Single(mail.Sent);
        Assert.Equal(("smtp.test", 2525, true), (settings.Host, settings.Port, settings.EnableSsl));
        Assert.Equal(["a@x.test", "b@x.test"], message.To);
        Assert.Equal("Status 500", message.Subject);
        Assert.True(message.IsHtml);
    }

    [Fact]
    public async Task Email_WithoutCredential_Fails()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(new EmailNode(new FakeMail()), Context(new { to = "a@x.test", subject = "s" })));
    }
}
