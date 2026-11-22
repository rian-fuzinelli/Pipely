"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { Button, ErrorText, Input, Label, PageHeader, Table, Td } from "@/components/ui";
import { api, errorText } from "@/lib/api";

type Plugin = { name: string; loaded: boolean; error: string | null; nodeTypes: string[] };

export default function SettingsPage() {
  const queryClient = useQueryClient();
  const settings = useQuery({ queryKey: ["settings"], queryFn: () => api.get<{ retentionDays: number }>("/settings") });
  const plugins = useQuery({ queryKey: ["plugins"], queryFn: () => api.get<Plugin[]>("/plugins") });
  const [days, setDays] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const save = useMutation({
    mutationFn: () => api.put("/settings", { retentionDays: Number(days) }),
    onSuccess: () => {
      setSaved(true);
      void queryClient.invalidateQueries({ queryKey: ["settings"] });
    },
  });

  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    setSaved(false);
    save.mutate();
  };

  const value = days ?? String(settings.data?.retentionDays ?? "");

  return (
    <>
      <PageHeader title="Settings" />
      <form onSubmit={onSubmit} className="mb-8 max-w-md space-y-3 rounded-lg border border-zinc-800 p-4">
        <label className="block">
          <Label hint="1–3650">History retention (days)</Label>
          <Input type="number" min={1} max={3650} required value={value} onChange={(e) => { setDays(e.target.value); setSaved(false); }} />
        </label>
        <p className="text-xs text-zinc-500">Finished executions older than this are purged daily, with their node runs and logs.</p>
        <ErrorText>{[settings.error, save.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>
        <div className="flex items-center gap-3">
          <Button variant="primary" type="submit" disabled={save.isPending || days === null}>Save</Button>
          {saved && <span className="text-sm text-emerald-300">Saved.</span>}
        </div>
      </form>

      <h2 className="mb-3 text-sm font-semibold text-zinc-300">Plugins</h2>
      <Table head={["Plugin", "Status", "Node types"]}>
        {plugins.data?.map((p) => (
          <tr key={p.name}>
            <Td className="text-zinc-100">{p.name}</Td>
            <Td className={p.loaded ? "text-emerald-300" : "text-rose-300"}>{p.loaded ? "Loaded" : p.error}</Td>
            <Td className="font-mono text-xs">{p.nodeTypes.join(", ")}</Td>
          </tr>
        ))}
      </Table>
      {plugins.isSuccess && plugins.data.length === 0 && <p className="mt-4 text-sm text-zinc-500">No plugins installed.</p>}
    </>
  );
}
