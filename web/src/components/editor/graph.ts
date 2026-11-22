import type { Edge, Node } from "@xyflow/react";
import type { FlowDefinition, FlowNode, NodeType } from "@/lib/types";

/** Data carried by each React Flow node: the stored node plus what the canvas needs to draw it. */
export type CanvasNodeData = {
  node: FlowNode;
  meta?: NodeType;
  status?: string;
  errors?: string[];
};

export type CanvasNode = Node<CanvasNodeData, "pipely">;

export const INPUT_PORT = "main";

export function toCanvas(definition: FlowDefinition, catalog: NodeType[]): { nodes: CanvasNode[]; edges: Edge[] } {
  const byType = new Map(catalog.map((t) => [t.type, t]));
  return {
    nodes: definition.nodes.map((n) => ({
      id: n.id,
      type: "pipely",
      position: { x: n.position.x, y: n.position.y },
      data: { node: n, meta: byType.get(n.type) },
    })),
    edges: definition.edges.map((e) => ({
      id: edgeId(e.from, e.fromPort, e.to, e.toPort),
      source: e.from,
      sourceHandle: e.fromPort,
      target: e.to,
      targetHandle: e.toPort,
    })),
  };
}

export function toDefinition(nodes: CanvasNode[], edges: Edge[]): FlowDefinition {
  return {
    nodes: nodes.map((n) => ({ ...n.data.node, position: { x: Math.round(n.position.x), y: Math.round(n.position.y) } })),
    edges: edges.map((e) => ({
      from: e.source,
      fromPort: e.sourceHandle ?? "main",
      to: e.target,
      toPort: e.targetHandle ?? INPUT_PORT,
    })),
  };
}

export const edgeId = (from: string, fromPort: string, to: string, toPort: string) => `${from}:${fromPort}->${to}:${toPort}`;

/** Node ids are short and human-readable, so expressions like `$node['http1']` stay legible. */
export function newNodeId(type: string, existing: CanvasNode[]): string {
  const base = (type.split(".").pop() ?? "node").replace(/[^a-z0-9]/gi, "").toLowerCase() || "node";
  const taken = new Set(existing.map((n) => n.id));
  let i = 1;
  while (taken.has(`${base}${i}`)) i++;
  return `${base}${i}`;
}

/** Fills parameters with schema defaults so a freshly dropped node starts from sensible values. */
export function defaultParameters(meta: NodeType): Record<string, unknown> {
  const result: Record<string, unknown> = {};
  for (const [key, schema] of Object.entries(meta.parametersSchema.properties ?? {})) {
    if (schema.default !== undefined) result[key] = schema.default;
  }
  return result;
}
