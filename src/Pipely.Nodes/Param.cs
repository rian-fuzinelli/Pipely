using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pipely.Nodes;

/// <summary>Typed reads of resolved node parameters with clear errors for missing or malformed values.</summary>
internal static class Param
{
    public static string Required(this JsonObject p, string name) =>
        p.Optional(name) is { Length: > 0 } value ? value : throw new ArgumentException($"Parameter '{name}' is required.");

    public static string? Optional(this JsonObject p, string name) => p[name] switch
    {
        null => null,
        JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
        var other => other.ToJsonString(),
    };

    public static bool Bool(this JsonObject p, string name, bool fallback = false) => p[name] switch
    {
        null => fallback,
        JsonValue v when v.GetValueKind() is JsonValueKind.True or JsonValueKind.False => v.GetValue<bool>(),
        JsonValue v when v.GetValueKind() == JsonValueKind.String && bool.TryParse(v.GetValue<string>(), out var parsed) => parsed,
        _ => throw new ArgumentException($"Parameter '{name}' must be true or false."),
    };

    public static int Int(this JsonObject p, string name, int fallback) => p[name] switch
    {
        null => fallback,
        JsonValue v when v.GetValueKind() == JsonValueKind.Number => v.GetValue<int>(),
        JsonValue v when v.GetValueKind() == JsonValueKind.String && int.TryParse(v.GetValue<string>(), out var parsed) => parsed,
        _ => throw new ArgumentException($"Parameter '{name}' must be a number."),
    };

    public static T Enum<T>(this JsonObject p, string name, T fallback)
        where T : struct, System.Enum =>
        p.Optional(name) is { } text
            ? System.Enum.TryParse<T>(text, ignoreCase: true, out var value) ? value : throw new ArgumentException($"Parameter '{name}' has an unknown value '{text}'.")
            : fallback;

    public static JsonObject Object(this JsonObject p, string name) => p[name] as JsonObject ?? [];

    public static JsonArray Array(this JsonObject p, string name) => p[name] as JsonArray ?? [];
}
