using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pipely.Sdk;

namespace Pipely.Nodes.Actions;

/// <summary>
/// One HTTP request per input item. Emits <c>{ status, headers, body }</c>; JSON bodies are parsed.
/// Credential types: <c>bearer {token}</c>, <c>header {name, value}</c>, <c>basic {username, password}</c>.
/// </summary>
[PipelyNode("action.http", Name = "HTTP Request", Category = "Actions", Icon = "globe",
    Description = "Call an API and return its response.",
    ParametersSchema = """
    {"type":"object","required":["url"],"properties":{
      "method":{"type":"string","enum":["GET","POST","PUT","PATCH","DELETE","HEAD"],"default":"GET"},
      "url":{"type":"string","title":"URL"},
      "query":{"type":"object","title":"Query parameters","additionalProperties":{"type":"string"}},
      "headers":{"type":"object","title":"Headers","additionalProperties":{"type":"string"}},
      "body":{"title":"Body","description":"Objects are sent as JSON, strings as text"},
      "failOnErrorStatus":{"type":"boolean","title":"Fail on 4xx/5xx","default":true}}}
    """)]
public sealed class HttpRequestNode(IHttpClientFactory httpClientFactory) : INodeExecutor
{
    public async Task<NodeResult> ExecuteAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(nameof(HttpRequestNode));
        var credential = await context.GetCredentialAsync(cancellationToken);
        var output = new List<JsonObject>(context.Items.Count);

        for (var i = 0; i < context.Items.Count; i++)
        {
            var p = context.GetParameters(i);
            using var request = BuildRequest(p, credential);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode && p.Bool("failOnErrorStatus", fallback: true))
            {
                throw new HttpRequestException($"{request.Method} {request.RequestUri} returned {status} {response.ReasonPhrase}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var (text, truncated) = await Limits.ReadBoundedAsync(stream, Limits.MaxItemBytes, cancellationToken);
            if (truncated)
            {
                context.Logger.LogWarning($"Response body of {request.RequestUri} exceeded {Limits.MaxItemBytes} bytes and was truncated.");
            }

            output.Add(new JsonObject
            {
                ["status"] = status,
                ["headers"] = Headers(response),
                ["body"] = ParseBody(text, response.Content.Headers.ContentType, truncated),
            });
        }

        return NodeResult.Main(output);
    }

    private static HttpRequestMessage BuildRequest(JsonObject p, JsonObject? credential)
    {
        var url = new StringBuilder(p.Required("url"));
        var query = p.Object("query");
        if (query.Count > 0)
        {
            url.Append(url.ToString().Contains('?', StringComparison.Ordinal) ? '&' : '?');
            url.AppendJoin('&', query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value?.ToString() ?? string.Empty)}"));
        }

        var request = new HttpRequestMessage(new HttpMethod(p.Optional("method") ?? "GET"), url.ToString());
        foreach (var (name, value) in p.Object("headers"))
        {
            request.Headers.TryAddWithoutValidation(name, value?.ToString());
        }

        request.Content = p["body"] switch
        {
            null => null,
            JsonValue v when v.GetValueKind() == JsonValueKind.String => new StringContent(v.GetValue<string>(), Encoding.UTF8, "text/plain"),
            var json => new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json"),
        };

        ApplyCredential(request, credential);
        return request;
    }

    private static void ApplyCredential(HttpRequestMessage request, JsonObject? credential)
    {
        if (credential is null)
        {
            return;
        }

        if (credential.Optional("token") is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        else if (credential.Optional("username") is { } user)
        {
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{credential.Optional("password")}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        }
        else if (credential.Optional("name") is { } header)
        {
            request.Headers.TryAddWithoutValidation(header, credential.Optional("value"));
        }
    }

    private static JsonObject Headers(HttpResponseMessage response)
    {
        var headers = new JsonObject();
        foreach (var (name, values) in response.Headers.Concat(response.Content.Headers))
        {
            headers[name.ToLowerInvariant()] = string.Join(", ", values);
        }

        return headers;
    }

    private static JsonNode? ParseBody(string text, MediaTypeHeaderValue? contentType, bool truncated)
    {
        if (text.Length == 0)
        {
            return null;
        }

        if (!truncated && contentType?.MediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true)
        {
            try
            {
                return JsonNode.Parse(text);
            }
            catch (JsonException)
            {
                // Fall through: servers sometimes lie about the content type.
            }
        }

        return JsonValue.Create(text);
    }
}
