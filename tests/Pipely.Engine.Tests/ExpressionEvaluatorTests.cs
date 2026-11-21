using System.Diagnostics;
using System.Text.Json.Nodes;
using Pipely.Engine.Expressions;

namespace Pipely.Engine.Tests;

public sealed class ExpressionEvaluatorTests
{
    private static readonly Guid ExecutionId = Guid.Parse("01890000-0000-7000-8000-000000000001");

    private static ExpressionScope Scope(JsonObject? json = null, Dictionary<string, JsonObject?>? nodes = null) =>
        new(json ?? new JsonObject { ["name"] = "report.csv", ["size"] = 42 },
            nodes ?? new Dictionary<string, JsonObject?> { ["HTTP"] = new JsonObject { ["status"] = 200 } },
            ExecutionId,
            new DateTimeOffset(2026, 11, 21, 12, 0, 0, TimeSpan.Zero));

    private static JsonNode? ResolveOne(string template, ExpressionScope? scope = null) =>
        ExpressionEvaluator.Resolve(new JsonObject { ["v"] = template }, scope ?? Scope())["v"];

    [Fact]
    public void SingleExpression_KeepsJsonType()
    {
        Assert.Equal(42, ResolveOne("{{ $json.size }}")!.GetValue<int>());
        Assert.Equal(200, ResolveOne("{{ $node['HTTP'].json.status }}")!.GetValue<int>());
        Assert.True(ResolveOne("{{ $json.size > 10 }}")!.GetValue<bool>());
    }

    [Fact]
    public void MixedText_IsInterpolated()
    {
        var result = ResolveOne("{{ $now.slice(0, 10) }}_{{ $json.name }} ({{ $execution.id }})");

        Assert.Equal($"2026-11-21_report.csv ({ExecutionId})", result!.GetValue<string>());
    }

    [Fact]
    public void MissingField_ResolvesToNull()
    {
        Assert.Null(ResolveOne("{{ $json.nope }}"));
        Assert.Equal("x-", ResolveOne("x-{{ $json.nope }}")!.GetValue<string>());
    }

    [Fact]
    public void NestedObjectsAndArrays_AreResolved_AndPlainValuesKept()
    {
        var parameters = new JsonObject
        {
            ["url"] = "https://api/{{ $json.name }}",
            ["retries"] = 3,
            ["headers"] = new JsonObject { ["x-size"] = "{{ $json.size }}" },
            ["list"] = new JsonArray("{{ $json.size * 2 }}", "plain"),
        };

        var resolved = ExpressionEvaluator.Resolve(parameters, Scope());

        Assert.Equal("https://api/report.csv", resolved["url"]!.GetValue<string>());
        Assert.Equal(3, resolved["retries"]!.GetValue<int>());
        Assert.Equal(42, resolved["headers"]!["x-size"]!.GetValue<int>());
        Assert.Equal(84, resolved["list"]![0]!.GetValue<int>());
        Assert.Equal("{{ $json.size }}", parameters["headers"]!["x-size"]!.GetValue<string>()); // input untouched
    }

    [Fact]
    public void InfiniteLoop_FailsWithinOneSecondOrSo()
    {
        var watch = Stopwatch.StartNew();

        Assert.Throws<ExpressionException>(() => ResolveOne("{{ (() => { while (true) {} })() }}"));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"took {watch.Elapsed}");
    }

    [Fact]
    public void ClrAndHostAccess_IsNotAvailable()
    {
        Assert.Throws<ExpressionException>(() => ResolveOne("{{ System.IO.File.ReadAllText('x') }}"));
        Assert.Null(ResolveOne("{{ typeof importNamespace === 'undefined' ? null : 1 }}"));
    }

    [Fact]
    public void SyntaxError_IsReportedWithExpression()
    {
        var ex = Assert.Throws<ExpressionException>(() => ResolveOne("{{ $json. }}"));

        Assert.Equal("$json.", ex.Expression);
    }
}
