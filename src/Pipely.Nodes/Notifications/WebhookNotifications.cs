using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Nodes.Notifications;

internal static class JsonPoster
{
    /// <summary>POSTs JSON and fails the node on a non-success status. Returns the status code.</summary>
    public static async Task<int> PostAsync(IHttpClientFactory factory, string url, JsonNode payload, CancellationToken ct)
    {
        var client = factory.CreateClient("notifications");
        using var response = await client.PostAsJsonAsync(url, payload, ct);
        if (!response.IsSuccessStatusCode)
        {
            // The URL often embeds a secret token (Discord/Slack), so it is not echoed.
            throw new HttpRequestException($"Notification endpoint returned {(int)response.StatusCode} {response.ReasonPhrase}.");
        }

        return (int)response.StatusCode;
    }

    /// <summary>Webhook URL from the credential (<c>url</c>) when attached, else from the parameter.</summary>
    public static string Url(JsonObject parameters, JsonObject? credential) =>
        credential?.Optional("url") ?? parameters.Required("url");
}

/// <summary>Posts each item (or a custom body) as JSON to any URL.</summary>
[PipelyNode("notify.webhook", Name = "Outgoing Webhook", Category = "Notifications", Icon = "send",
    Description = "POST items as JSON to another service.",
    ParametersSchema = """
    {"type":"object","properties":{
      "url":{"type":"string","title":"URL (or attach a credential with 'url')"},
      "body":{"title":"Body","description":"Defaults to the item itself"}}}
    """)]
public sealed class WebhookNotificationNode(IHttpClientFactory http) : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var credential = await context.GetCredentialAsync(cancellationToken);
        for (var i = 0; i < context.Items.Count; i++)
        {
            var p = context.GetParameters(i);
            var body = p["body"]?.DeepClone() ?? context.Items[i].DeepClone();
            await JsonPoster.PostAsync(http, JsonPoster.Url(p, credential), body, cancellationToken);
        }

        return NodeResult.Main(context.Items);
    }
}

[PipelyNode("notify.discord", Name = "Discord", Category = "Notifications", Icon = "discord",
    Description = "Send a message to a Discord channel webhook.",
    ParametersSchema = """
    {"type":"object","required":["message"],"properties":{
      "url":{"type":"string","title":"Webhook URL (prefer a credential with 'url')"},
      "message":{"type":"string","title":"Message","maxLength":2000},
      "username":{"type":"string","title":"Bot name"}}}
    """)]
public sealed class DiscordNode(IHttpClientFactory http) : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var credential = await context.GetCredentialAsync(cancellationToken);
        for (var i = 0; i < context.Items.Count; i++)
        {
            var p = context.GetParameters(i);
            var payload = new JsonObject { ["content"] = p.Required("message") };
            if (p.Optional("username") is { } username)
            {
                payload["username"] = username;
            }

            await JsonPoster.PostAsync(http, JsonPoster.Url(p, credential), payload, cancellationToken);
        }

        return NodeResult.Main(context.Items);
    }
}

[PipelyNode("notify.slack", Name = "Slack", Category = "Notifications", Icon = "slack",
    Description = "Send a message to a Slack incoming webhook.",
    ParametersSchema = """
    {"type":"object","required":["message"],"properties":{
      "url":{"type":"string","title":"Webhook URL (prefer a credential with 'url')"},
      "message":{"type":"string","title":"Message (Slack mrkdwn)"}}}
    """)]
public sealed class SlackNode(IHttpClientFactory http) : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var credential = await context.GetCredentialAsync(cancellationToken);
        for (var i = 0; i < context.Items.Count; i++)
        {
            var p = context.GetParameters(i);
            await JsonPoster.PostAsync(http, JsonPoster.Url(p, credential), new JsonObject { ["text"] = p.Required("message") }, cancellationToken);
        }

        return NodeResult.Main(context.Items);
    }
}
