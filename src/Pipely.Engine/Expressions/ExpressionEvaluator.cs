using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jint;
using Jint.Native;
using Jint.Runtime;
using JsEngine = Jint.Engine;
using JsonParser = Jint.Native.Json.JsonParser;
using JsonSerializer = Jint.Native.Json.JsonSerializer;

namespace Pipely.Engine.Expressions;

public sealed class ExpressionException(string expression, string reason, Exception? inner = null)
    : Exception($"Expression '{{{{{expression}}}}}' failed: {reason}", inner)
{
    public string Expression { get; } = expression;
}

/// <summary>Values visible to expressions: <c>$json</c>, <c>$node["Name"].json</c>, <c>$execution.id</c>, <c>$now</c>.</summary>
public sealed record ExpressionScope(
    JsonObject? Json,
    IReadOnlyDictionary<string, JsonObject?> NodeOutputs,
    Guid ExecutionId,
    DateTimeOffset Now);

/// <summary>
/// Resolves <c>{{ js }}</c> templates inside node parameters with a sandboxed Jint engine:
/// no CLR access, 1 s timeout, bounded memory and recursion.
/// A string that is exactly one expression keeps the expression's JSON type; otherwise results are interpolated as text.
/// </summary>
public static partial class ExpressionEvaluator
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    [GeneratedRegex(@"\{\{(.+?)\}\}", RegexOptions.Singleline)]
    private static partial Regex Template();

    public static JsonObject Resolve(JsonObject parameters, ExpressionScope scope)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        JsEngine? engine = null;
        return (JsonObject)ResolveNode(parameters, scope, ref engine)!;
    }

    private static JsonNode? ResolveNode(JsonNode? node, ExpressionScope scope, ref JsEngine? engine)
    {
        switch (node)
        {
            case JsonObject obj:
                var resolvedObject = new JsonObject();
                foreach (var (key, value) in obj)
                {
                    resolvedObject[key] = ResolveNode(value, scope, ref engine);
                }

                return resolvedObject;

            case JsonArray array:
                var resolvedArray = new JsonArray();
                foreach (var item in array)
                {
                    resolvedArray.Add(ResolveNode(item, scope, ref engine));
                }

                return resolvedArray;

            case JsonValue value when value.TryGetValue<string>(out var text) && text.Contains("{{", StringComparison.Ordinal):
                return ResolveString(text, scope, ref engine);

            default:
                return node?.DeepClone();
        }
    }

    private static JsonNode? ResolveString(string text, ExpressionScope scope, ref JsEngine? engine)
    {
        var matches = Template().Matches(text);
        if (matches.Count == 0)
        {
            return JsonValue.Create(text);
        }

        engine ??= CreateEngine(scope);

        if (matches.Count == 1 && matches[0].Value == text.Trim())
        {
            return Evaluate(engine, matches[0].Groups[1].Value);
        }

        var local = engine;
        return JsonValue.Create(Template().Replace(text, m => Evaluate(local, m.Groups[1].Value) switch
        {
            null => string.Empty,
            JsonValue v when v.TryGetValue<string>(out var s) => s,
            var other => other.ToJsonString(),
        }));
    }

    private static JsonNode? Evaluate(JsEngine engine, string expression)
    {
        try
        {
            var result = engine.Evaluate(expression);
            if (result.IsUndefined() || result.IsNull())
            {
                return null;
            }

            var json = new JsonSerializer(engine).Serialize(result, JsValue.Undefined, JsValue.Undefined);
            return json.IsUndefined() ? null : JsonNode.Parse(json.AsString());
        }
        catch (TimeoutException ex)
        {
            throw new ExpressionException(expression.Trim(), "timed out", ex);
        }
        catch (Exception ex) when (ex is JavaScriptException or JintException or MemoryLimitExceededException)
        {
            throw new ExpressionException(expression.Trim(), ex.Message, ex);
        }
    }

    private static JsEngine CreateEngine(ExpressionScope scope)
    {
        var engine = new JsEngine(o => o
            .TimeoutInterval(Timeout)
            .LimitMemory(16_000_000)
            .LimitRecursion(64)
            .MaxStatements(100_000)
            .Strict());

        var parser = new JsonParser(engine);
        var nodes = new JsonObject();
        foreach (var (name, firstItem) in scope.NodeOutputs)
        {
            nodes[name] = new JsonObject { ["json"] = firstItem?.DeepClone() };
        }

        engine.SetValue("$json", parser.Parse((scope.Json ?? []).ToJsonString()));
        engine.SetValue("$node", parser.Parse(nodes.ToJsonString()));
        engine.SetValue("$execution", parser.Parse(new JsonObject { ["id"] = scope.ExecutionId.ToString() }.ToJsonString()));
        engine.SetValue("$now", scope.Now.ToString("O"));
        return engine;
    }
}
