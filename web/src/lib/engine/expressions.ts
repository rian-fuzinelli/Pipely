/**
 * Browser port of Pipely's expression resolver, for the home-page playground.
 * Source of truth: src/Pipely.Engine/Expressions/ExpressionEvaluator.cs (keep the two in step).
 *
 * - Every string containing {{ ... }} is resolved; objects and arrays are walked, other values kept.
 * - A string that is exactly one expression keeps the JSON type of the result (number, boolean, object...).
 * - Mixed text is interpolated: null becomes "", strings are inserted as-is, anything else as JSON.
 * - undefined/null results become null; results go through a JSON round trip, like Jint's serializer.
 * - Scripts run in strict mode with $json, $node['id or name'].json, $execution.id and $now.
 */
export type Json = null | boolean | number | string | Json[] | { [key: string]: Json };
export type JsonObject = { [key: string]: Json };

export interface ExpressionScope {
  json: JsonObject | null;
  /** First output item of every node that already ran, keyed by node id and by name. */
  nodes: Record<string, JsonObject | null>;
  executionId: string;
  now: Date;
}

export class ExpressionError extends Error {
  constructor(public expression: string, reason: string) {
    super(`Expression '{{${expression}}}' failed: ${reason}`);
  }
}

const template = () => /\{\{([\s\S]+?)\}\}/g;

/** .NET's round-trip "O" format in UTC, e.g. 2026-11-21T12:00:00.0000000+00:00, which is what $now holds. */
export function formatRoundTrip(date: Date): string {
  const iso = date.toISOString(); // 2026-11-21T12:00:00.000Z
  return `${iso.slice(0, 19)}.${iso.slice(20, 23)}0000+00:00`;
}

function evaluate(expression: string, scope: ExpressionScope): Json {
  const nodes: Record<string, { json: Json }> = {};
  for (const [name, first] of Object.entries(scope.nodes)) nodes[name] = { json: clone(first) };

  let result: unknown;
  try {
    // Direct eval inside a strict function: the expression sees only the four Pipely variables as locals,
    // and its value is the completion value of the last statement (as with Jint's Evaluate).
    const run = new Function("$json", "$node", "$execution", "$now", '"use strict"; return eval(arguments[4]);');
    result = run(clone(scope.json ?? {}), nodes, { id: scope.executionId }, formatRoundTrip(scope.now), expression);
  } catch (e) {
    throw new ExpressionError(expression.trim(), e instanceof Error ? e.message : String(e));
  }

  if (result === undefined || result === null) return null;
  const text = JSON.stringify(result);
  return text === undefined ? null : (JSON.parse(text) as Json);
}

function resolveString(text: string, scope: ExpressionScope): Json {
  const matches = [...text.matchAll(template())];
  if (matches.length === 0) return text;

  if (matches.length === 1 && matches[0][0] === text.trim()) {
    return evaluate(matches[0][1], scope);
  }

  return text.replace(template(), (_, expression: string) => {
    const value = evaluate(expression, scope);
    if (value === null) return "";
    return typeof value === "string" ? value : JSON.stringify(value);
  });
}

function resolveNode(node: Json, scope: ExpressionScope): Json {
  if (Array.isArray(node)) return node.map((item) => resolveNode(item, scope));
  if (node !== null && typeof node === "object") {
    const out: JsonObject = {};
    for (const [key, value] of Object.entries(node)) out[key] = resolveNode(value, scope);
    return out;
  }
  if (typeof node === "string" && node.includes("{{")) return resolveString(node, scope);
  return node;
}

/** Resolves every {{ }} in a node's parameters against one item. The input is never modified. */
export function resolve(parameters: JsonObject, scope: ExpressionScope): JsonObject {
  return resolveNode(parameters, scope) as JsonObject;
}

const clone = <T extends Json | null>(value: T): T => (value === null ? value : (JSON.parse(JSON.stringify(value)) as T));
