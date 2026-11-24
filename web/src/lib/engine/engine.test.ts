import { describe, expect, it } from "vitest";
import { ExpressionError, formatRoundTrip, resolve, type ExpressionScope, type JsonObject } from "./expressions";
import { NodeError, runIf, runPlayground, runSet } from "./nodes";

// Same scope and cases as tests/Pipely.Engine.Tests/ExpressionEvaluatorTests.cs.
const executionId = "01890000-0000-7000-8000-000000000001";
const scope = (json: JsonObject = { name: "report.csv", size: 42 }): ExpressionScope => ({
  json,
  nodes: { HTTP: { status: 200 } },
  executionId,
  now: new Date(Date.UTC(2026, 10, 21, 12, 0, 0)),
});
const one = (template: string, s = scope()) => resolve({ v: template }, s).v;

describe("expressions (port of ExpressionEvaluator)", () => {
  it("keeps the JSON type of a single expression", () => {
    expect(one("{{ $json.size }}")).toBe(42);
    expect(one("{{ $node['HTTP'].json.status }}")).toBe(200);
    expect(one("{{ $json.size > 10 }}")).toBe(true);
  });

  it("interpolates mixed text", () => {
    expect(one("{{ $now.slice(0, 10) }}_{{ $json.name }} ({{ $execution.id }})")).toBe(`2026-11-21_report.csv (${executionId})`);
  });

  it("resolves a missing field to null, and to empty text inside a string", () => {
    expect(one("{{ $json.nope }}")).toBeNull();
    expect(one("x-{{ $json.nope }}")).toBe("x-");
  });

  it("walks nested objects and arrays and keeps plain values, without touching the input", () => {
    const parameters: JsonObject = {
      url: "https://api/{{ $json.name }}",
      retries: 3,
      headers: { "x-size": "{{ $json.size }}" },
      list: ["{{ $json.size * 2 }}", "plain"],
    };

    const resolved = resolve(parameters, scope());

    expect(resolved).toEqual({ url: "https://api/report.csv", retries: 3, headers: { "x-size": 42 }, list: [84, "plain"] });
    expect((parameters.headers as JsonObject)["x-size"]).toBe("{{ $json.size }}");
  });

  it("reports syntax errors with the expression", () => {
    try {
      one("{{ $json. }}");
      expect.unreachable();
    } catch (e) {
      expect(e).toBeInstanceOf(ExpressionError);
      expect((e as ExpressionError).expression).toBe("$json.");
      expect((e as Error).message).toMatch(/^Expression '\{\{\$json\.\}\}' failed: /);
    }
  });

  it("formats $now like .NET's round-trip format", () => {
    expect(formatRoundTrip(new Date(Date.UTC(2026, 10, 21, 12, 0, 0, 5)))).toBe("2026-11-21T12:00:00.0050000+00:00");
  });

  it("serializes objects and drops functions like Jint", () => {
    expect(one("{{ ({ a: 1, f: () => 1 }) }}")).toEqual({ a: 1 });
    expect(one("{{ (() => 1) }}")).toBeNull();
  });
});

describe("Set and If (ports of SetNode and IfNode)", () => {
  it("Set copies the item and writes fields, or starts empty with keepOnlySet", () => {
    const items = [{ a: 1, b: 2 }];
    expect(runSet(items, () => ({ fields: [{ name: "c", value: 3 }] }))).toEqual([{ a: 1, b: 2, c: 3 }]);
    expect(runSet(items, () => ({ keepOnlySet: true, fields: [{ name: "c", value: 3 }] }))).toEqual([{ c: 3 }]);
    expect(items).toEqual([{ a: 1, b: 2 }]);
  });

  it("Set requires a field name; keepOnlySet must be a boolean", () => {
    expect(() => runSet([{}], () => ({ fields: [{ value: 1 }] }))).toThrow("Parameter 'name' is required.");
    expect(() => runSet([{}], () => ({ keepOnlySet: 3, fields: [] }))).toThrow("Parameter 'keepOnlySet' must be true or false.");
  });

  it("If routes by the condition, accepts 'true'/'false' text and rejects other values", () => {
    const ports = runIf([{ n: 1 }, { n: 5 }], (i) => ({ condition: i === 1 }));
    expect(ports).toEqual({ true: [{ n: 5 }], false: [{ n: 1 }] });
    expect(runIf([{}], () => ({ condition: "true" })).true).toHaveLength(1);
    expect(runIf([{}], () => ({})).false).toHaveLength(1);
    expect(() => runIf([{}], () => ({ condition: 1 }))).toThrow("Parameter 'condition' must be true or false.");
  });

  it("runs Items -> Set -> If with $json per item and $node by id or name", () => {
    const result = runPlayground(
      [{ name: "a.csv", size: 10 }, { name: "b.csv", size: 2000 }],
      { fields: [{ name: "kb", value: "{{ $json.size / 1000 }}" }, { name: "first", value: "{{ $node['items'].json.name }}" }] },
      { condition: "{{ $json.kb >= 1 }}" },
      { executionId, now: new Date(0) },
    );

    expect(result.set[1]).toEqual({ name: "b.csv", size: 2000, kb: 2, first: "a.csv" });
    expect(result.ports.true.map((i) => i.name)).toEqual(["b.csv"]);
    expect(result.ports.false.map((i) => i.name)).toEqual(["a.csv"]);
  });

  it("names the node that failed", () => {
    try {
      runPlayground([{}], { fields: [] }, { condition: "{{ 42 }}" }, { executionId, now: new Date(0) });
      expect.unreachable();
    } catch (e) {
      expect(e).toBeInstanceOf(NodeError);
      expect((e as NodeError).nodeId).toBe("if");
    }
  });
});
