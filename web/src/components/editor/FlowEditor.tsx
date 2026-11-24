"use client";

import {
  addEdge, Background, BackgroundVariant, Controls, MiniMap, ReactFlow, ReactFlowProvider, useEdgesState, useNodesState,
  useReactFlow, type Connection, type Edge,
} from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import clsx from "clsx";
import { ArrowLeft, CircleAlert, CircleCheck, Play, Plus, Save, Square, Upload, X } from "lucide-react";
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
/** Horizontal step between click-added nodes: node width (224 px) plus room for a visible pipe. */
const NODE_SPACING = 300;

export function FlowEditor({ flowId }: { flowId: string }) {
  const flow = useQuery({ queryKey: ["flow", flowId], queryFn: () => api.get<FlowDetail>(`/flows/${flowId}`) });
  const catalog = useQuery({ queryKey: ["catalog"], queryFn: () => api.get<NodeType[]>("/nodes/catalog"), staleTime: Infinity });

  if (flow.error) return <ErrorText>{errorText(flow.error)}</ErrorText>;
  if (!flow.data || !catalog.data) return <p className="p-8 text-sm text-ink-soft">Loading the flow…</p>;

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
  const [paletteOpen, setPaletteOpen] = useState(false);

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

  // Pipes show the run: items flow into the node that is working, and pipes that carried items stay teal.
  const viewEdges = useMemo(
    () =>
      edges.map((e) => {
        const from = statuses[e.source];
        const to = statuses[e.target];
        const live = !!execution && !finished.has(execution.status);
        const flowing = from === "Succeeded" && (to === "Running" || (!to && live));
        const done = from === "Succeeded" && to === "Succeeded";
        return { ...e, className: flowing ? "pipe-flow" : done ? "pipe-done" : undefined };
      }),
    [edges, statuses, execution],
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
          ?? (last ? { x: last.position.x + NODE_SPACING, y: last.position.y } : screenToFlowPosition({ x: window.innerWidth / 2, y: window.innerHeight / 2 }));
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

  const savedState = dirty ? "Unsaved changes" : published ? `v${versions.data!.length} published` : "Draft";
  const hasNodeErrors = Object.keys(nodeErrors).length > 0;

  return (
    <div className="flex h-[calc(100dvh-104px)] flex-col md:h-dvh">
      <header className="flex flex-wrap items-center gap-x-3 gap-y-2 border-b border-line bg-paper px-3 py-2 md:px-4">
        <Link href="/flows" aria-label="Back to flows" className="rounded-md p-1.5 text-ink-soft hover:bg-chalk hover:text-ink">
          <ArrowLeft className="h-4 w-4" />
        </Link>
        <Input
          aria-label="Flow name"
          value={name}
          onChange={(e) => {
            setName(e.target.value);
            touch();
          }}
          disabled={!canEdit}
          className="h-8 w-56 border-transparent bg-transparent font-medium hover:border-line focus:bg-paper disabled:bg-transparent md:w-72"
        />
        <span
          data-testid="save-state"
          className={clsx(
            "inline-flex items-center rounded-full px-2.5 py-0.5 text-xs font-medium",
            dirty ? "bg-brass-wash text-brass" : published ? "bg-pipe-wash text-pipe-deep" : "bg-chalk text-ink-soft",
          )}
        >
          {savedState}
        </span>
        <div className="ml-auto flex flex-wrap items-center gap-2">
          {execution && (
            <Link
              href={`/executions/${execution.id}`}
              className="mr-1 flex items-center gap-2 rounded-md px-2 py-1 text-[13px] text-ink-soft hover:bg-chalk hover:text-ink"
            >
              Last run <Badge status={execution.status} />
            </Link>
          )}
          {canEdit && (
            <>
              <Button variant="quiet" onClick={() => save.mutate()} disabled={!dirty || save.isPending}>
                <Save className="h-4 w-4" aria-hidden />
                Save draft
              </Button>
              <Button onClick={() => publish.mutate()} disabled={publish.isPending}>
                <Upload className="h-4 w-4" aria-hidden />
                Publish
              </Button>
              {running ? (
                <Button variant="danger" onClick={() => cancel.mutate()} disabled={cancel.isPending}>
                  <Square className="h-3.5 w-3.5" aria-hidden />
                  Cancel run
                </Button>
              ) : (
                <Button
                  variant="primary"
                  onClick={() => run.mutate()}
                  disabled={run.isPending || !published || dirty}
                  title={!published ? "Publish the flow first" : dirty ? "Save and publish your changes first" : undefined}
                >
                  <Play className="h-3.5 w-3.5" aria-hidden />
                  Run
                </Button>
              )}
            </>
          )}
        </div>
      </header>

      {flow.triggerError && (
        <div role="alert" className="flex items-start gap-2 border-b border-signal/25 bg-signal-wash px-4 py-2 text-sm text-signal">
          <CircleAlert className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
          <span>Trigger is not running: {flow.triggerError} It is retried automatically.</span>
        </div>
      )}
      {message && (
        <div
          role="status"
          className={clsx(
            "flex animate-toast items-center gap-2 border-b px-4 py-2 text-sm",
            hasNodeErrors ? "border-signal/25 bg-signal-wash text-signal" : "border-moss/25 bg-moss-wash text-moss",
          )}
        >
          {hasNodeErrors ? <CircleAlert className="h-4 w-4 shrink-0" aria-hidden /> : <CircleCheck className="h-4 w-4 shrink-0" aria-hidden />}
          <span>{message}</span>
          <button onClick={() => setMessage(null)} aria-label="Dismiss" className="ml-auto rounded p-0.5 opacity-70 hover:opacity-100">
            <X className="h-4 w-4" />
          </button>
        </div>
      )}
      {(error || execution?.status === "Failed") && (
        <div className="border-b border-line bg-paper px-4 pt-2">
          <ErrorText>{error || execution?.error}</ErrorText>
        </div>
      )}

      <div className="relative flex min-h-0 flex-1">
        {canEdit && (
          <div className={clsx("md:static md:flex", paletteOpen ? "absolute inset-y-0 left-0 z-20 flex shadow-xl" : "hidden")}>
            <Palette
              catalog={catalog}
              onAdd={(t) => {
                addNode(t);
                setPaletteOpen(false);
              }}
            />
          </div>
        )}
        <div
          className="relative flex-1 bg-chalk"
          onDragOver={(e) => {
            e.preventDefault();
            e.dataTransfer.dropEffect = "move";
          }}
          onDrop={onDrop}
        >
          <ReactFlow
            nodes={viewNodes}
            edges={viewEdges}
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
            onPaneClick={() => {
              setSelectedId(null);
              setPaletteOpen(false);
            }}
            onNodesDelete={(deleted) => deleted.some((d) => d.id === selectedId) && setSelectedId(null)}
            nodesDraggable={canEdit}
            nodesConnectable={canEdit}
            elementsSelectable
            deleteKeyCode={canEdit ? ["Backspace", "Delete"] : null}
            colorMode="light"
            fitView
            fitViewOptions={{ maxZoom: 1 }}
          >
            {/* Drafting paper: a fine grid with a heavier line every five squares. */}
            <Background id="minor" variant={BackgroundVariant.Lines} gap={20} color="#e4e8e5" />
            <Background id="major" variant={BackgroundVariant.Lines} gap={100} color="#d2d9d4" />
            <Controls />
            <MiniMap pannable zoomable className="!hidden md:!block" nodeColor="#b9c2bd" maskColor="rgba(242,244,241,0.7)" />
          </ReactFlow>

          {nodes.length === 0 && (
            <div className="pointer-events-none absolute inset-0 flex items-center justify-center p-6">
              <p className="max-w-xs rounded-[var(--radius-fitting)] border border-dashed border-line-strong bg-paper/90 px-5 py-4 text-center text-sm text-ink-soft">
                {canEdit
                  ? "Start with a trigger (Manual, Schedule, Folder or Webhook), then add the steps that follow it."
                  : "This flow has no nodes yet."}
              </p>
            </div>
          )}

          {canEdit && (
            <Button
              variant="primary"
              className="absolute bottom-4 left-1/2 z-10 -translate-x-1/2 shadow-md md:hidden"
              onClick={() => setPaletteOpen((o) => !o)}
            >
              <Plus className="h-4 w-4" aria-hidden />
              Add node
            </Button>
          )}
        </div>
        {selected && (
          <div className="absolute inset-0 z-30 flex md:static md:z-auto">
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
              onClose={() => setSelectedId(null)}
            />
          </div>
        )}
      </div>
    </div>
  );
}
