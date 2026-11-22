"use client";

import { useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useState } from "react";
import { Badge, Button, ErrorText, Input, PageHeader, Select, Table, Td } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { fmtDate, fmtDuration } from "@/lib/format";
import { useExecutionEvents } from "@/lib/signalr";
import type { ExecutionSummary, FlowSummary, Page } from "@/lib/types";

const PAGE_SIZE = 50;
const statuses = ["Queued", "Running", "Succeeded", "Failed", "Cancelled"];

export default function ExecutionsPage() {
  const queryClient = useQueryClient();
  const [flowId, setFlowId] = useState("");
  const [status, setStatus] = useState("");
  const [from, setFrom] = useState("");
  const [page, setPage] = useState(1);

  const flows = useQuery({ queryKey: ["flows"], queryFn: () => api.get<FlowSummary[]>("/flows") });
  const params = new URLSearchParams({ page: String(page), pageSize: String(PAGE_SIZE) });
  if (flowId) params.set("flowId", flowId);
  if (status) params.set("status", status);
  if (from) params.set("from", new Date(from).toISOString());
  const executions = useQuery({
    queryKey: ["executions", params.toString()],
    queryFn: () => api.get<Page<ExecutionSummary>>(`/executions?${params}`),
  });

  // Any execution-level change refreshes the list.
  useExecutionEvents("all", (e) => {
    if (e.kind === "Execution") void queryClient.invalidateQueries({ queryKey: ["executions"] });
  });

  const flowName = new Map((flows.data ?? []).map((f) => [f.id, f.name]));
  const total = executions.data?.total ?? 0;
  const pages = Math.max(1, Math.ceil(total / PAGE_SIZE));

  return (
    <>
      <PageHeader title="Executions">
        <Select aria-label="Flow" value={flowId} onChange={(e) => { setFlowId(e.target.value); setPage(1); }} className="w-48">
          <option value="">All flows</option>
          {flows.data?.map((f) => <option key={f.id} value={f.id}>{f.name}</option>)}
        </Select>
        <Select aria-label="Status" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }} className="w-36">
          <option value="">Any status</option>
          {statuses.map((s) => <option key={s}>{s}</option>)}
        </Select>
        <Input aria-label="From" type="datetime-local" value={from} onChange={(e) => { setFrom(e.target.value); setPage(1); }} className="w-52" />
      </PageHeader>
      <ErrorText>{executions.error && errorText(executions.error)}</ErrorText>
      <Table head={["Status", "Flow", "Trigger", "Queued", "Duration", "Error"]}>
        {executions.data?.items.map((x) => (
          <tr key={x.id} data-testid="execution-row" className="hover:bg-zinc-900/60">
            <Td><Link href={`/executions/${x.id}`}><Badge status={x.status} /></Link></Td>
            <Td><Link href={`/executions/${x.id}`} className="text-zinc-100 hover:text-violet-300">{flowName.get(x.flowId) ?? x.flowId.slice(0, 8)}</Link></Td>
            <Td>{x.trigger}{x.parentExecutionId && <span className="ml-1 text-xs text-zinc-500">(retry)</span>}</Td>
            <Td>{fmtDate(x.queuedAt)}</Td>
            <Td>{fmtDuration(x.startedAt, x.finishedAt)}</Td>
            <Td className="max-w-sm truncate text-rose-300">{x.error}</Td>
          </tr>
        ))}
      </Table>
      <div className="mt-4 flex items-center justify-end gap-3 text-sm text-zinc-400">
        <span>{total} executions</span>
        <Button onClick={() => setPage((p) => p - 1)} disabled={page <= 1}>Previous</Button>
        <span>{page} / {pages}</span>
        <Button onClick={() => setPage((p) => p + 1)} disabled={page >= pages}>Next</Button>
      </div>
    </>
  );
}
