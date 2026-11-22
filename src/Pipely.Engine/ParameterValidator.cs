using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Pipely.Domain.Flows;

namespace Pipely.Engine;

/// <summary>
/// Publish-time checks that need the node catalog: required parameters are filled in, and every
/// <c>$node['x']</c> in an expression names another node of the flow (by id or by name).
/// </summary>
public static partial class ParameterValidator
{
    [GeneratedRegex("""\$node\[\s*(['"])(?<ref>.+?)\1\s*\]""")]
    private static partial Regex NodeReference();

    public static IEnumerable<FlowValidationError> Validate(FlowDefinition definition, NodeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(registry);

        foreach (var node in definition.Nodes)
        {
            var parameters = node.Parameters is { ValueKind: JsonValueKind.Object } p ? JsonNode.Parse(p.GetRawText())!.AsObject() : [];

            if (registry.Contains(node.Type))
            {
                foreach (var missing in MissingRequired(registry.Get(node.Type).Metadata.ParametersSchema, parameters))
                {
                    yield return new FlowValidationError(node.Id, $"'{missing}' is required.");
                }
            }

            var others = definition.Nodes.Where(n => n.Id != node.Id).SelectMany(n => new[] { n.Id, n.Name }).ToHashSet(StringComparer.Ordinal);
            var references = NodeReference().Matches(parameters.ToJsonString(JsonOptions)).Select(m => m.Groups["ref"].Value).Distinct(StringComparer.Ordinal);
            foreach (var reference in references.Where(r => !others.Contains(r)))
            {
                yield return new FlowValidationError(node.Id, $"$node['{reference}'] does not match any other node's id or name.");
            }
        }
    }

    // Unescaped so quotes inside expressions stay as typed (the default encoder turns ' into ').
    private static readonly JsonSerializerOptions JsonOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static IEnumerable<string> MissingRequired(string schemaJson, JsonObject parameters)
    {
        using var schema = JsonDocument.Parse(schemaJson);
        if (!schema.RootElement.TryGetProperty("required", out var required) || required.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        var properties = schema.RootElement.TryGetProperty("properties", out var props) ? props : default;
        foreach (var key in required.EnumerateArray().Select(r => r.GetString()).OfType<string>())
        {
            var hasDefault = properties.ValueKind == JsonValueKind.Object
                && properties.TryGetProperty(key, out var prop)
                && prop.TryGetProperty("default", out _);
            if (!hasDefault && IsEmpty(parameters[key]))
            {
                yield return properties.ValueKind == JsonValueKind.Object
                    && properties.TryGetProperty(key, out var p)
                    && p.TryGetProperty("title", out var title)
                        ? title.GetString() ?? key
                        : key;
            }
        }
    }

    private static bool IsEmpty(JsonNode? value) => value switch
    {
        null => true,
        JsonValue v when v.TryGetValue<string>(out var s) => string.IsNullOrWhiteSpace(s),
        JsonArray a => a.Count == 0,
        _ => false,
    };
}
