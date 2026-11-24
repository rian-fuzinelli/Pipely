"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import clsx from "clsx";
import { Pencil, Plus, Search, Trash2 } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { Button, EmptyState, ErrorText, Input, PageHeader, Table, Td } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { useCan } from "@/lib/auth";
import { fmtAgo, fmtDate } from "@/lib/format";
import type { FlowDetail, FlowSummary } from "@/lib/types";

const parseTags = (text: string) => text.split(",").map((t) => t.trim()).filter(Boolean);

function FlowState({ flow }: { flow: FlowSummary }) {
  if (flow.triggerError) {
    return (
      <span className="inline-flex items-center gap-1.5 text-[13px] font-medium text-signal" title={flow.triggerError} data-testid="trigger-error">
        <span aria-hidden className="h-2 w-2 rounded-full bg-signal" />
        Trigger error
      </span>
    );
  }

  return (
    <span className={clsx("inline-flex items-center gap-1.5 text-[13px] font-medium", flow.isActive ? "text-moss" : "text-ink-faint")}>
      <span aria-hidden className={clsx("h-2 w-2 rounded-full", flow.isActive ? "bg-moss" : "border border-ink-faint")} />
      {flow.isActive ? "Active" : "Inactive"}
      {!flow.currentVersionId && <span className="font-normal text-ink-faint">(draft)</span>}
    </span>
  );
}

export default function FlowsPage() {
  const canEdit = useCan("Editor");
  const router = useRouter();
  const queryClient = useQueryClient();
  const [filter, setFilter] = useState("");
  const [editing, setEditing] = useState<{ id: string; name: string; tags: string } | null>(null);

  const flows = useQuery({ queryKey: ["flows"], queryFn: () => api.get<FlowSummary[]>("/flows") });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ["flows"] });

  const create = useMutation({
    mutationFn: () => api.post<FlowDetail>("/flows", { name: "Untitled flow", tags: [] }),
    onSuccess: (flow) => router.push(`/flows/${flow.id}`),
  });

  const save = useMutation({
    mutationFn: (e: { id: string; name: string; tags: string }) => api.put(`/flows/${e.id}`, { name: e.name, tags: parseTags(e.tags) }),
    onSuccess: () => {
      setEditing(null);
      void refresh();
    },
  });

  const toggle = useMutation({
    mutationFn: (f: FlowSummary) => api.post(`/flows/${f.id}/${f.isActive ? "deactivate" : "activate"}`),
    onSettled: refresh,
  });

  const remove = useMutation({ mutationFn: (id: string) => api.del(`/flows/${id}`), onSettled: refresh });

  const term = filter.toLowerCase();
  const all = flows.data ?? [];
  const visible = all.filter((f) => !term || f.name.toLowerCase().includes(term) || f.tags.some((t) => t.toLowerCase().includes(term)));

  return (
    <>
      <PageHeader title="Flows" description="Each flow starts from one trigger and passes items from node to node.">
        <div className="relative">
          <Search aria-hidden className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-ink-faint" />
          <Input aria-label="Filter flows" placeholder="Filter by name or tag" value={filter} onChange={(e) => setFilter(e.target.value)} className="w-56 pl-8" />
        </div>
        {/* With no flows yet, the empty state below holds the only "New flow" button. */}
        {canEdit && all.length > 0 && (
          <Button variant="primary" onClick={() => create.mutate()} disabled={create.isPending}>
            <Plus className="h-4 w-4" aria-hidden />
            New flow
          </Button>
        )}
      </PageHeader>

      <ErrorText>{[flows.error, create.error, save.error, toggle.error, remove.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>

      {flows.isSuccess && all.length === 0 ? (
        <EmptyState
          title="No flows yet"
          action={canEdit && <Button variant="primary" onClick={() => create.mutate()} disabled={create.isPending}><Plus className="h-4 w-4" aria-hidden />New flow</Button>}
        >
          A flow watches for something (a schedule, a file, a webhook) and runs the steps you connect after it.
        </EmptyState>
      ) : (
        <Table head={["Flow", "State", "Updated", ""]}>
          {visible.map((f) =>
            editing?.id === f.id ? (
              <tr key={f.id} className="bg-pipe-wash/40">
                <Td>
                  <Input aria-label="Name" value={editing.name} onChange={(e) => setEditing({ ...editing, name: e.target.value })} />
                </Td>
                <Td className="min-w-48" >
                  <Input aria-label="Tags" placeholder="Tags, comma separated" value={editing.tags} onChange={(e) => setEditing({ ...editing, tags: e.target.value })} />
                </Td>
                <Td />
                <Td className="whitespace-nowrap text-right">
                  <div className="flex justify-end gap-2">
                    <Button variant="primary" onClick={() => save.mutate(editing)}>Save</Button>
                    <Button onClick={() => setEditing(null)}>Cancel</Button>
                  </div>
                </Td>
              </tr>
            ) : (
              <tr key={f.id} data-testid="flow-row" className="transition-colors hover:bg-chalk/60">
                <Td>
                  <Link href={`/flows/${f.id}`} className="font-medium text-ink underline-offset-4 hover:text-pipe hover:underline">
                    {f.name}
                  </Link>
                  {f.tags.length > 0 && (
                    <div className="mt-1 flex flex-wrap gap-1">
                      {f.tags.map((t) => (
                        <span key={t} className="rounded-full border border-line px-2 text-xs leading-5 text-ink-soft">{t}</span>
                      ))}
                    </div>
                  )}
                </Td>
                <Td><FlowState flow={f} /></Td>
                <Td className="whitespace-nowrap text-ink-soft"><span title={fmtDate(f.updatedAt)}>{fmtAgo(f.updatedAt)}</span></Td>
                <Td className="whitespace-nowrap text-right">
                  {canEdit && (
                    <div className="flex items-center justify-end gap-1">
                      <Button onClick={() => toggle.mutate(f)} disabled={!f.currentVersionId && !f.isActive} title={!f.currentVersionId ? "Publish the flow first" : undefined}>
                        {f.isActive ? "Deactivate" : "Activate"}
                      </Button>
                      <Button variant="quiet" aria-label="Rename" title="Rename and tag" onClick={() => setEditing({ id: f.id, name: f.name, tags: f.tags.join(", ") })}>
                        <Pencil className="h-4 w-4" aria-hidden />
                      </Button>
                      <Button variant="quiet" aria-label="Delete" title="Delete" className="hover:text-signal" onClick={() => confirm(`Delete "${f.name}"? Its run history is deleted too.`) && remove.mutate(f.id)}>
                        <Trash2 className="h-4 w-4" aria-hidden />
                      </Button>
                    </div>
                  )}
                </Td>
              </tr>
            ),
          )}
        </Table>
      )}
      {flows.isSuccess && all.length > 0 && visible.length === 0 && <p className="mt-6 text-sm text-ink-soft">No flow matches “{filter}”.</p>}
    </>
  );
}
