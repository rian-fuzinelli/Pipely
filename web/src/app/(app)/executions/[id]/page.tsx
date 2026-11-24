"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import clsx from "clsx";
import { RotateCcw } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { use, useState, type ReactNode } from "react";
import { JsonBlock } from "@/components/editor/ConfigPanel";
import { Badge, Button, ErrorText, PageHeader } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { useCan } from "@/lib/auth";
import { fmtAgo, fmtDate, fmtDuration } from "@/lib/format";
import { useExecutionEvents } from "@/lib/signalr";
import type { ExecutionDetail, ExecutionSummary, LogEntry } from "@/lib/types";

const levelColor: Record<string, string> = { Information: "text-ink", Warning: "text-brass", Error: "text-signal" };

const lampColor: Record<string, string> = {
  Running: "bg-water animate-lamp",
  Succeeded: "bg-moss",
  Failed: "bg-signal",
  Cancelled: "bg-brass",
  Skipped: "bg-line-strong",
};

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
  if (!detail.data) return <p className="text-sm text-ink-soft">Loading the run…</p>;

  const { execution: x, nodeRuns } = detail.data;
  const run = nodeRuns.find((r) => r.id === selected) ?? nodeRuns.at(-1);
  const visibleLogs = (logs.data ?? []).filter((l) => !selected || l.nodeId === run?.nodeId);
  const active = x.status === "Queued" || x.status === "Running";

  return (
    <>
      <PageHeader title="Execution">
        <Link href={`/flows/${x.flowId}`}><Button>Open flow</Button></Link>
        {canEdit && x.status === "Failed" && (
          <Button variant="primary" onClick={() => retry.mutate()} disabled={retry.isPending}>
            <RotateCcw className="h-4 w-4" aria-hidden />
            Retry from failure
          </Button>
        )}
        {canEdit && active && <Button variant="danger" onClick={() => cancel.mutate()}>Cancel</Button>}
      </PageHeader>
      <ErrorText>{[retry.error, cancel.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>

      <dl className="mb-8 grid grid-cols-2 gap-x-6 gap-y-4 rounded-[var(--radius-fitting)] border border-line bg-paper px-5 py-4 text-sm md:grid-cols-5">
        <Fact label="Status"><span data-testid="execution-status"><Badge status={x.status} /></span></Fact>
        <Fact label="Started by">{x.trigger}</Fact>
        <Fact label="Queued"><span title={fmtDate(x.queuedAt)}>{fmtAgo(x.queuedAt)}</span></Fact>
        <Fact label="Duration"><span className="tabular-nums">{fmtDuration(x.startedAt, x.finishedAt)}</span></Fact>
        <Fact label="Retry of">
          {x.parentExecutionId ? (
            <Link className="font-mono text-[13px] text-pipe underline-offset-4 hover:underline" href={`/executions/${x.parentExecutionId}`}>
              {x.parentExecutionId.slice(0, 8)}
            </Link>
          ) : (
            "—"
          )}
        </Fact>
        {x.error && <div className="col-span-full rounded-md bg-signal-wash px-3 py-2 text-[13px] text-signal">{x.error}</div>}
      </dl>

      <div className="grid gap-8 lg:grid-cols-[17rem_1fr]">
        <section aria-labelledby="nodes-heading">
          <h2 id="nodes-heading" className="mb-3 text-[15px] font-semibold text-ink">Nodes, in run order</h2>
          {/* The run as a pipe: each node a lamp on the line, in the order it ran. */}
          <ol className="relative">
            {nodeRuns.length > 1 && <span aria-hidden className="absolute bottom-4 left-[15px] top-4 w-[3px] rounded-full bg-line" />}
            {nodeRuns.map((r) => {
              const current = r.id === run?.id && !!selected;
              return (
                <li key={r.id} className="relative">
                  <button
                    onClick={() => setSelected(r.id === selected ? null : r.id)}
                    aria-pressed={current}
                    className={clsx(
                      "flex w-full items-center gap-3 rounded-md py-2 pl-2 pr-3 text-left text-sm transition-colors hover:bg-paper",
                      current && "bg-paper ring-1 ring-line",
                    )}
                  >
                    <span className="relative z-10 flex h-4 w-4 shrink-0 items-center justify-center rounded-full border-2 border-paper bg-paper">
                      <span className={clsx("h-3 w-3 rounded-full", lampColor[r.status] ?? "bg-ink-faint")} />
                    </span>
                    <span className="min-w-0 flex-1 truncate font-medium text-ink">
                      {r.nodeId}
                      {r.attempt > 1 && <span className="ml-1 font-normal text-ink-faint">attempt {r.attempt}</span>}
                    </span>
                    <span className="text-[13px] text-ink-soft">{r.status}</span>
                  </button>
                </li>
              );
            })}
          </ol>
          {nodeRuns.length === 0 && <p className="text-sm text-ink-soft">No node has run yet.</p>}
        </section>

        <div className="min-w-0 space-y-8">
          {run && (
            <section className="space-y-3">
              <h2 className="text-[15px] font-semibold text-ink">
                {run.nodeId}
                <span className="ml-2 text-[13px] font-normal text-ink-soft">
                  {run.status}, {fmtDuration(run.startedAt, run.finishedAt)}
                </span>
              </h2>
              {run.error && <p className="rounded-md bg-signal-wash px-3 py-2 text-[13px] text-signal">{run.error}</p>}
              <div className="grid gap-3 xl:grid-cols-2">
                <JsonBlock title="Input" value={run.input} />
                <JsonBlock title="Output" value={run.output} />
              </div>
            </section>
          )}

          <section>
            <h2 className="mb-3 text-[15px] font-semibold text-ink">
              Logs
              {selected && run && <span className="ml-2 text-[13px] font-normal text-ink-soft">from {run.nodeId}</span>}
            </h2>
            <div className="max-h-96 overflow-auto rounded-[var(--radius-fitting)] border border-line bg-paper px-4 py-3 font-mono text-xs leading-relaxed">
              {visibleLogs.map((l) => (
                <div key={l.id} className={clsx("flex gap-3", levelColor[l.level] ?? "text-ink")}>
                  <span className="shrink-0 tabular-nums text-ink-faint">{new Date(l.timestamp).toLocaleTimeString()}</span>
                  {l.nodeId && <span className="shrink-0 text-pipe">{l.nodeId}</span>}
                  <span className="min-w-0 break-words">{l.message}</span>
                </div>
              ))}
              {visibleLogs.length === 0 && <span className="font-sans text-[13px] text-ink-faint">No log lines.</span>}
            </div>
          </section>
        </div>
      </div>
    </>
  );
}

function Fact({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-xs text-ink-faint">{label}</dt>
      <dd className="mt-0.5 truncate text-ink">{children}</dd>
    </div>
  );
}
