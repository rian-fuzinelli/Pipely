"use client";

import {
  addEdge, Background, Controls, MiniMap, ReactFlow, ReactFlowProvider, useEdgesState, useNodesState, useReactFlow,
  type Connection, type Edge,
} from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useCallback, useEffect, useMemo, useState, type DragEvent } from "react";
import { Badge, Button, ErrorText, Input } from "@/components/ui";
import { api, ApiError, errorText } from "@/lib/api";
import { useCan } from "@/lib/auth";
import { useExecutionEvents } from "@/lib/signalr";
import type { Credential, ExecutionDetail, ExecutionSummary, FlowDetail, FlowVersion, NodeType } from "@/lib/types";
import { ConfigPanel } from "./ConfigPanel";
import { defaultParameters, edgeId, newNodeId, toCanvas, toDefinition, type CanvasNode } from "./graph";
import { DRAG_MIME, Palette } from "./Palette";
import { PipelyNode } from "./PipelyNode";

const nodeTypes = { pipely: PipelyNode };
const finished = new Set(["Succeeded", "Failed", "Cancelled"]);

export function FlowEditor({ flowId }: { flowId: string }) {
  const flow = useQuery({ queryKey: ["flow", flowId], queryFn: () => api.get<FlowDetail>(`/flows/${flowId}`) });
  const catalog = useQuery({ queryKey: ["catalog"], queryFn: () => api.get<NodeType[]>("/nodes/catalog"), staleTime: Infinity });

  if (flow.error) return <ErrorText>{errorText(flow.error)}</ErrorText>;
  if (!flow.data || !catalog.data) return <p className="text-sm text-zinc-500">Loading…</p>;

  return (
    <ReactFlowProvider>
      <Editor flow={flow.data} catalog={catalog.data} />
    </ReactFlowProvider>
  );
}

function Editor({ flow, catalog }: { flow: FlowDetail; catalog: NodeType[] }) {
  const canEdit = useCan("Editor");
  const queryClient = useQueryClient();
  const { screenToFlowPosition } = useReactFlow();
  const initial = useMemo(() => toCanvas(flow.definition, catalog), [flow.definition, catalog]);
  const [nodes, setNodes, onNodesChange] = useNodesState<CanvasNode>(initial.nodes);
  const [edges, setEdges, onEdgesChange] = useEdgesState<Edge>(initial.edges);
  const [name, setName] = useState(flow.name);
  const [dirty, setDirty] = useState(false);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [nodeErrors, setNodeErrors] = useState<Record<string, string[]>>({});
  const [message, setMessage] = useState<string | null>(null);
  const [execution, setExecution] = useState<ExecutionSummary | null>(null);
  const [statuses, setStatuses] = useState<Record<string, string>>({});

  const credentials = useQuery({ queryKey: ["credentials"], queryFn: () => api.get<Credential[]>("/credentials") });
  const versions = useQuery({ queryKey: ["versions", flow.id], queryFn: () => api.get<FlowVersion[]>(`/flows/${flow.id}/versions`) });
  const detail = useQuery({
    queryKey: ["execution", execution?.id],
    queryFn: () => api.get<ExecutionDetail>(`/executions/${execution!.id}`),
    enabled: !!execution,
    // Events can arrive before the hub subscription is in place (fast runs), so poll until the run ends.
    refetchInterval: (q) => (q.state.data && finished.has(q.state.data.execution.status) ? false : 1000),
  });

  const byType = useMemo(() => new Map(catalog.map((t) => [t.type, t])), [catalog]);

  // Live progress: node events color the canvas, the execution event ends the run.
  useExecutionEvents(execution?.id ?? null, (e) => {
    if (e.kind === "Node" && e.nodeId) setStatuses((s) => ({ ...s, [e.nodeId!]: e.status }));
    if (e.kind === "Execution") setExecution((x) => (x ? { ...x, status: e.status as ExecutionSummary["status"], error: e.message ?? x.error } : x));
  });

  // The stored execution is authoritative; merge it over whatever live events already showed.
  useEffect(() => {
    if (!detail.data) return;
    setStatuses((s) => ({ ...s, ...Object.fromEntries(detail.data.nodeRuns.map((r) => [r.nodeId, r.status])) }));
    setExecution(detail.data.execution);
  }, [detail.data]);

  const viewNodes = useMemo(
    () => nodes.map((n) => ({ ...n, data: { ...n.data, status: statuses[n.id], errors: nodeErrors[n.id] } })),
    [nodes, statuses, nodeErrors],
  );

  const touch = () => {
    setDirty(true);
    setMessage(null);
  };

  const addNode = useCallback(
    (meta: NodeType, position?: { x: number; y: number }) => {
      setNodes((current) => {
        const id = newNodeId(meta.type, current);
        // Clicked (not dropped) nodes go to the right of the last one, so they never stack.
        const last = current.at(-1);
        const at = position
          ?? (last ? { x: last.position.x + 260, y: last.position.y } : screenToFlowPosition({ x: window.innerWidth / 2, y: window.innerHeight / 2 }));
        const node: CanvasNode = {
          id,
          type: "pipely",
          position: at,
          data: { meta, node: { id, type: meta.type, name: meta.name, typeVersion: meta.version, position: at, parameters: defaultParameters(meta) } },
        };
        setSelectedId(id);
        return [...current, node];
      });
      touch();
    },
    [screenToFlowPosition, setNodes],
  );

  const onDrop = (e: DragEvent) => {
    e.preventDefault();
    const meta = byType.get(e.dataTransfer.getData(DRAG_MIME));
    if (meta && canEdit) addNode(meta, screenToFlowPosition({ x: e.clientX, y: e.clientY }));
  };

  const onConnect = (c: Connection) => {
    if (!c.source || !c.target || c.source === c.target) return;
    const id = edgeId(c.source, c.sourceHandle ?? "main", c.target, c.targetHandle ?? "main");
    setEdges((es) => (es.some((x) => x.id === id) ? es : addEdge({ ...c, id }, es)));
    touch();
  };

  const save = useMutation({
    mutationFn: () => api.put<FlowDetail>(`/flows/${flow.id}`, { name, tags: flow.tags, definition: toDefinition(nodes, edges) }),
    onSuccess: (saved) => {
      setDirty(false);
      queryClient.setQueryData(["flow", flow.id], saved);
      void queryClient.invalidateQueries({ queryKey: ["flows"] });
    },
  });

  const publish = useMutation({
    mutationFn: async () => {
      if (dirty) await save.mutateAsync();
      return api.post<FlowVersion>(`/flows/${flow.id}/publish`);
    },
    onSuccess: (v) => {
      setNodeErrors({});
      setMessage(`Published version ${v.number}.`);
      void queryClient.invalidateQueries({ queryKey: ["versions", flow.id] });
      void queryClient.invalidateQueries({ queryKey: ["flows"] });
    },
    onError: (e) => {
      if (e instanceof ApiError && Object.keys(e.errors).length) {
        setNodeErrors(e.errors);
        const flowLevel = e.errors.flow?.join(" ");
        setMessage(`The flow has errors. ${flowLevel ?? "Fix the highlighted nodes."}`);
      }
    },
  });

  const run = useMutation({
    mutationFn: () => api.post<ExecutionSummary>(`/flows/${flow.id}/run`, { items: [] }),
    onSuccess: (x) => {
      setStatuses({});
      setExecution(x);
    },
  });

  const cancel = useMutation({ mutationFn: () => api.post(`/executions/${execution!.id}/cancel`) });

  const selected = nodes.find((n) => n.id === selectedId);
  const running = !!execution && !finished.has(execution.status);
  const published = (versions.data?.length ?? 0) > 0;

  const deleteSelected = () => {
    if (!selectedId) return;
    setNodes((ns) => ns.filter((n) => n.id !== selectedId));
    setEdges((es) => es.filter((e) => e.source !== selectedId && e.target !== selectedId));
    setSelectedId(null);
    touch();
  };

  const error = [save.error, run.error, cancel.error, publish.error instanceof ApiError && Object.keys(publish.error.errors).length ? null : publish.error]
    .filter(Boolean)
    .map(errorText)
    .join(" ");

  return (
    <div className="-m-6 flex h-screen flex-col">
      <header className="flex items-center gap-3 border-b border-zinc-800 px-4 py-2">
        <Link href="/flows" className="text-sm text-zinc-500 hover:text-zinc-200">← Flows</Link>
        <Input
          aria-label="Flow name"
          value={name}
          onChange={(e) => { setName(e.target.value); touch(); }}
          disabled={!canEdit}
          className="w-64"
        />
        <span className="text-xs text-zinc-500" data-testid="save-state">
          {dirty ? "Unsaved changes" : published ? `v${versions.data!.length} published` : "Draft"}
        </span>
        <div className="ml-auto flex items-center gap-2">
          {execution && (
            <Link href={`/executions/${execution.id}`} className="flex items-center gap-2 text-xs text-zinc-400 hover:text-zinc-200">
              Last run <Badge status={execution.status} />
            </Link>
          )}
          {canEdit && (
            <>
              <Button onClick={() => save.mutate()} disabled={!dirty || save.isPending}>Save draft</Button>
              <Button onClick={() => publish.mutate()} disabled={publish.isPending}>Publish</Button>
              {running ? (
                <Button variant="danger" onClick={() => cancel.mutate()} disabled={cancel.isPending}>Cancel run</Button>
              ) : (
                <Button
                  variant="primary"
                  onClick={() => run.mutate()}
                  disabled={run.isPending || !published || dirty}
                  title={!published ? "Publish the flow first" : dirty ? "Save and publish your changes first" : undefined}
                >
                  Run
                </Button>
              )}
            </>
          )}
        </div>
      </header>
      {flow.triggerError && (
        <div role="alert" className="border-b border-rose-900 bg-rose-950/40 px-4 py-1.5 text-sm text-rose-300">
          Trigger is not running: {flow.triggerError} It is retried automatically.
        </div>
      )}
      {(message || error || execution?.error) && (
        <div className="border-b border-zinc-800 px-4 py-1.5 text-sm">
          {message && <span className="text-zinc-300">{message} </span>}
          <ErrorText>{error || (execution?.status === "Failed" ? execution.error : null)}</ErrorText>
        </div>
      )}
      <div className="flex min-h-0 flex-1">
        {canEdit && <Palette catalog={catalog} onAdd={(t) => addNode(t)} />}
        <div className="flex-1" onDragOver={(e) => { e.preventDefault(); e.dataTransfer.dropEffect = "move"; }} onDrop={onDrop}>
          <ReactFlow
            nodes={viewNodes}
            edges={edges}
            nodeTypes={nodeTypes}
            onNodesChange={(changes) => {
              onNodesChange(changes);
              if (changes.some((c) => c.type === "position" || c.type === "remove")) touch();
            }}
            onEdgesChange={(changes) => {
              onEdgesChange(changes);
              if (changes.some((c) => c.type === "remove")) touch();
            }}
            onConnect={onConnect}
            onNodeClick={(_, n) => setSelectedId(n.id)}
            onPaneClick={() => setSelectedId(null)}
            onNodesDelete={(deleted) => deleted.some((d) => d.id === selectedId) && setSelectedId(null)}
            nodesDraggable={canEdit}
            nodesConnectable={canEdit}
            elementsSelectable
            deleteKeyCode={canEdit ? ["Backspace", "Delete"] : null}
            colorMode="dark"
            fitView
            fitViewOptions={{ maxZoom: 1 }}
          >
            <Background gap={20} />
            <Controls />
            <MiniMap pannable zoomable />
          </ReactFlow>
        </div>
        {selected && (
          <ConfigPanel
            key={selected.id}
            node={selected.data.node}
            meta={selected.data.meta ?? byType.get(selected.data.node.type)}
            errors={nodeErrors[selected.id]}
            run={detail.data?.nodeRuns.filter((r) => r.nodeId === selected.id).at(-1)}
            credentials={credentials.data ?? []}
            readOnly={!canEdit}
            onChange={(node) => {
              setNodes((ns) => ns.map((n) => (n.id === node.id ? { ...n, data: { ...n.data, node } } : n)));
              touch();
            }}
            onDelete={deleteSelected}
          />
        )}
      </div>
    </div>
  );
}
