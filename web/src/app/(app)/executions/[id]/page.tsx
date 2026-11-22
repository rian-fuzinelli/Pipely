"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import clsx from "clsx";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { use, useState } from "react";
import { JsonBlock } from "@/components/editor/ConfigPanel";
import { Badge, Button, ErrorText, PageHeader } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { useCan } from "@/lib/auth";
import { fmtDate, fmtDuration } from "@/lib/format";
import { useExecutionEvents } from "@/lib/signalr";
import type { ExecutionDetail, ExecutionSummary, LogEntry } from "@/lib/types";

const levelColor: Record<string, string> = { Information: "text-zinc-300", Warning: "text-amber-300", Error: "text-rose-300" };

export default function ExecutionPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const canEdit = useCan("Editor");
  const router = useRouter();
  const queryClient = useQueryClient();
  const [selected, setSelected] = useState<string | null>(null);

  const detail = useQuery({ queryKey: ["execution", id], queryFn: () => api.get<ExecutionDetail>(`/executions/${id}`) });
  const logs = useQuery({ queryKey: ["logs", id], queryFn: () => api.get<LogEntry[]>(`/executions/${id}/logs`) });

  useExecutionEvents(id, () => {
    void queryClient.invalidateQueries({ queryKey: ["execution", id] });
    void queryClient.invalidateQueries({ queryKey: ["logs", id] });
  });

  const retry = useMutation({
    mutationFn: () => api.post<ExecutionSummary>(`/executions/${id}/retry`),
    onSuccess: (x) => router.push(`/executions/${x.id}`),
  });
  const cancel = useMutation({ mutationFn: () => api.post(`/executions/${id}/cancel`) });

  if (detail.error) return <ErrorText>{errorText(detail.error)}</ErrorText>;
  if (!detail.data) return <p className="text-sm text-zinc-500">Loading…</p>;

  const { execution: x, nodeRuns } = detail.data;
  const run = nodeRuns.find((r) => r.id === selected) ?? nodeRuns.at(-1);
  const visibleLogs = (logs.data ?? []).filter((l) => !selected || l.nodeId === run?.nodeId);
  const active = x.status === "Queued" || x.status === "Running";

  return (
    <>
      <PageHeader title="Execution">
        <Link href={`/flows/${x.flowId}`}><Button>Open flow</Button></Link>
        {canEdit && x.status === "Failed" && (
          <Button variant="primary" onClick={() => retry.mutate()} disabled={retry.isPending}>Retry from failure</Button>
        )}
        {canEdit && active && <Button variant="danger" onClick={() => cancel.mutate()}>Cancel</Button>}
      </PageHeader>
      <ErrorText>{[retry.error, cancel.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>

      <dl className="mb-6 grid grid-cols-2 gap-4 rounded-lg border border-zinc-800 p-4 text-sm md:grid-cols-5">
        <div><dt className="text-xs text-zinc-500">Status</dt><dd data-testid="execution-status"><Badge status={x.status} /></dd></div>
        <div><dt className="text-xs text-zinc-500">Trigger</dt><dd>{x.trigger}</dd></div>
        <div><dt className="text-xs text-zinc-500">Queued</dt><dd>{fmtDate(x.queuedAt)}</dd></div>
        <div><dt className="text-xs text-zinc-500">Duration</dt><dd>{fmtDuration(x.startedAt, x.finishedAt)}</dd></div>
        <div>
          <dt className="text-xs text-zinc-500">Retry of</dt>
          <dd>{x.parentExecutionId ? <Link className="text-violet-300" href={`/executions/${x.parentExecutionId}`}>{x.parentExecutionId.slice(0, 8)}</Link> : "—"}</dd>
        </div>
        {x.error && <div className="col-span-full text-rose-300">{x.error}</div>}
      </dl>

      <div className="grid gap-6 lg:grid-cols-[18rem_1fr]">
        <div className="space-y-1">
          <p className="mb-2 text-xs font-semibold uppercase text-zinc-500">Nodes</p>
          {nodeRuns.map((r) => (
            <button
              key={r.id}
              onClick={() => setSelected(r.id === selected ? null : r.id)}
              className={clsx("flex w-full items-center justify-between rounded-md px-2 py-1.5 text-left text-sm hover:bg-zinc-900", r.id === run?.id && selected && "bg-zinc-900")}
            >
              <span className="truncate">{r.nodeId}{r.attempt > 1 && <span className="text-xs text-zinc-500"> #{r.attempt}</span>}</span>
              <Badge status={r.status} />
            </button>
          ))}
          {nodeRuns.length === 0 && <p className="text-sm text-zinc-500">No node has run yet.</p>}
        </div>

        <div className="min-w-0 space-y-4">
          {run && (
            <div className="space-y-2">
              <p className="text-sm text-zinc-300">
                <span className="font-medium">{run.nodeId}</span> — {run.status}, {fmtDuration(run.startedAt, run.finishedAt)}
              </p>
              {run.error && <p className="text-sm text-rose-300">{run.error}</p>}
              <div className="grid gap-3 xl:grid-cols-2">
                <JsonBlock title="Input" value={run.input} />
                <JsonBlock title="Output" value={run.output} />
              </div>
            </div>
          )}
          <div>
            <p className="mb-2 text-xs font-semibold uppercase text-zinc-500">Logs {selected && run ? `(${run.nodeId})` : ""}</p>
            <div className="max-h-96 overflow-auto rounded-lg bg-zinc-900 p-3 font-mono text-xs">
              {visibleLogs.map((l) => (
                <div key={l.id} className={levelColor[l.level] ?? "text-zinc-300"}>
                  <span className="text-zinc-600">{new Date(l.timestamp).toLocaleTimeString()} </span>
                  {l.nodeId && <span className="text-violet-300">[{l.nodeId}] </span>}
                  {l.message}
                </div>
              ))}
              {visibleLogs.length === 0 && <span className="text-zinc-500">No logs.</span>}
            </div>
          </div>
        </div>
      </div>
    </>
  );
}
