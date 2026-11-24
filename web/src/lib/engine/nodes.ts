/**
 * Browser ports of the Set and If nodes for the playground, plus a tiny three-node runner.
 * Sources of truth: src/Pipely.Nodes/Logic/SetNode.cs, IfNode.cs and Param.cs (Bool, Required, Array).
 */
import { resolve, type ExpressionScope, type Json, type JsonObject } from "./expressions";

export class NodeError extends Error {
  constructor(public nodeId: string, message: string) {
    super(message);
  }
}

/** Param.Bool: true/false, or the strings "true"/"false"; missing means the fallback. */
function bool(p: JsonObject, name: string, fallback = false): boolean {
  const v = p[name];
  if (v === undefined || v === null) return fallback;
  if (typeof v === "boolean") return v;
  if (typeof v === "string" && /^(true|false)$/i.test(v.trim())) return v.trim().toLowerCase() === "true";
  throw new Error(`Parameter '${name}' must be true or false.`);
}

/** Param.Required: a non-empty string. */
function required(p: JsonObject, name: string): string {
  const v = p[name];
  if (typeof v === "string" && v.length > 0) return v;
  if (typeof v === "number" || typeof v === "boolean") return String(v);
  throw new Error(`Parameter '${name}' is required.`);
}

type Params = (index: number) => JsonObject;

/** SetNode: copy each item (or start empty with keepOnlySet) and write the configured fields. */
export function runSet(items: JsonObject[], params: Params): JsonObject[] {
  return items.map((item, i) => {
    const p = params(i);
    const out: JsonObject = bool(p, "keepOnlySet") ? {} : (JSON.parse(JSON.stringify(item)) as JsonObject);
    const fields = Array.isArray(p.fields) ? p.fields : [];
    for (const field of fields) {
      if (field === null || typeof field !== "object" || Array.isArray(field)) continue;
      out[required(field, "name")] = (field.value ?? null) as Json;
    }
    return out;
  });
}

/** IfNode: route each item to "true" or "false" by its resolved condition. */
export function runIf(items: JsonObject[], params: Params): { true: JsonObject[]; false: JsonObject[] } {
  const ports = { true: [] as JsonObject[], false: [] as JsonObject[] };
  items.forEach((item, i) => (bool(params(i), "condition") ? ports.true : ports.false).push(item));
  return ports;
}

export interface PlaygroundResult {
  set: JsonObject[];
  ports: { true: JsonObject[]; false: JsonObject[] };
}

/**
 * Runs Items -> Set -> If the way the engine does: parameters are resolved per item against $json (the item)
 * and $node (the first output item of each earlier node, by id and by name).
 */
export function runPlayground(
  items: JsonObject[],
  setParameters: JsonObject,
  ifParameters: JsonObject,
  context: { executionId: string; now: Date },
): PlaygroundResult {
  const scope = (json: JsonObject | null, nodes: ExpressionScope["nodes"]): ExpressionScope => ({ json, nodes, ...context });
  const first = (list: JsonObject[]) => list[0] ?? null;

  const afterTrigger = { items: first(items), Items: first(items) };
  let set: JsonObject[];
  try {
    set = runSet(items, (i) => resolve(setParameters, scope(items[i] ?? null, afterTrigger)));
  } catch (e) {
    throw new NodeError("set", e instanceof Error ? e.message : String(e));
  }

  const afterSet = { ...afterTrigger, set: first(set), Set: first(set) };
  try {
    return { set, ports: runIf(set, (i) => resolve(ifParameters, scope(set[i] ?? null, afterSet))) };
  } catch (e) {
    throw new NodeError("if", e instanceof Error ? e.message : String(e));
  }
}
