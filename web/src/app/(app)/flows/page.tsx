"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { Button, ErrorText, Input, PageHeader, Table, Td } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { useCan } from "@/lib/auth";
import { fmtDate } from "@/lib/format";
import type { FlowDetail, FlowSummary } from "@/lib/types";

const parseTags = (text: string) => text.split(",").map((t) => t.trim()).filter(Boolean);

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
  const visible = (flows.data ?? []).filter(
    (f) => !term || f.name.toLowerCase().includes(term) || f.tags.some((t) => t.toLowerCase().includes(term)),
  );

  return (
    <>
      <PageHeader title="Flows">
        <Input placeholder="Filter by name or tag" value={filter} onChange={(e) => setFilter(e.target.value)} className="w-56" />
        {canEdit && (
          <Button variant="primary" onClick={() => create.mutate()} disabled={create.isPending}>
            New flow
          </Button>
        )}
      </PageHeader>
      <ErrorText>{[flows.error, create.error, save.error, toggle.error, remove.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>
      <Table head={["Name", "Tags", "Status", "Published", "Updated", ""]}>
        {visible.map((f) =>
          editing?.id === f.id ? (
            <tr key={f.id}>
              <Td>
                <Input aria-label="Name" value={editing.name} onChange={(e) => setEditing({ ...editing, name: e.target.value })} />
              </Td>
              <Td>
                <Input aria-label="Tags" placeholder="comma, separated" value={editing.tags} onChange={(e) => setEditing({ ...editing, tags: e.target.value })} />
              </Td>
              <Td />
              <Td />
              <Td />
              <Td className="space-x-2 whitespace-nowrap text-right">
                <Button variant="primary" onClick={() => save.mutate(editing)}>Save</Button>
                <Button onClick={() => setEditing(null)}>Cancel</Button>
              </Td>
            </tr>
          ) : (
            <tr key={f.id} data-testid="flow-row">
              <Td>
                <Link href={`/flows/${f.id}`} className="font-medium text-zinc-100 hover:text-violet-300">{f.name}</Link>
              </Td>
              <Td>
                <div className="flex flex-wrap gap-1">
                  {f.tags.map((t) => <span key={t} className="rounded bg-zinc-800 px-1.5 py-0.5 text-xs text-zinc-300">{t}</span>)}
                </div>
              </Td>
              <Td>
                {f.triggerError ? (
                  <span className="text-rose-300" title={f.triggerError} data-testid="trigger-error">Trigger error</span>
                ) : (
                  <span className={f.isActive ? "text-emerald-300" : "text-zinc-500"}>{f.isActive ? "Active" : "Inactive"}</span>
                )}
              </Td>
              <Td>{f.currentVersionId ? "yes" : "draft only"}</Td>
              <Td>{fmtDate(f.updatedAt)}</Td>
              <Td className="space-x-2 whitespace-nowrap text-right">
                {canEdit && (
                  <>
                    <Button onClick={() => setEditing({ id: f.id, name: f.name, tags: f.tags.join(", ") })}>Rename</Button>
                    <Button onClick={() => toggle.mutate(f)} disabled={!f.currentVersionId && !f.isActive}>
                      {f.isActive ? "Deactivate" : "Activate"}
                    </Button>
                    <Button variant="danger" onClick={() => confirm(`Delete "${f.name}"?`) && remove.mutate(f.id)}>Delete</Button>
                  </>
                )}
              </Td>
            </tr>
          ),
        )}
      </Table>
      {flows.isSuccess && visible.length === 0 && <p className="mt-6 text-center text-sm text-zinc-500">No flows yet.</p>}
    </>
  );
}
