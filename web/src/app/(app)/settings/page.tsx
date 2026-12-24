"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { Badge, Button, EmptyState, ErrorText, Input, Label, PageHeader, Section, Table, Td } from "@/components/ui";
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
      <Section title="History">
      <form onSubmit={onSubmit} className="max-w-md space-y-3 rounded-[var(--radius-fitting)] border border-line bg-paper p-5">
        <label className="block">
          <Label hint="1–3650">History retention (days)</Label>
          <Input type="number" min={1} max={3650} required disabled={!settings.data} value={value} onChange={(e) => { setDays(e.target.value); setSaved(false); }} />
        </label>
        <p className="text-[13px] text-ink-soft">Finished executions older than this are purged daily, with their node runs and logs.</p>
        <ErrorText>{[settings.error, save.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>
        <div className="flex items-center gap-3">
          <Button variant="primary" type="submit" disabled={save.isPending || days === null}>Save</Button>
          {saved && <span role="status" className="text-sm text-moss animate-toast">Saved.</span>}
        </div>
      </form>

      </Section>
      <Section title="Plugins">
      <Table head={["Plugin", "Status", "Node types"]}>
        {plugins.data?.map((p) => (
          <tr key={p.name}>
            <Td className="font-medium">{p.name}</Td>
            <Td>{p.loaded ? <Badge status="Succeeded" /> : <span className="text-[13px] text-signal">{p.error}</span>}</Td>
            <Td className="font-mono text-xs">{p.nodeTypes.join(", ")}</Td>
          </tr>
        ))}
      </Table>
      {plugins.isSuccess && plugins.data.length === 0 && (
        <EmptyState title="No plugins installed">Copy the plugin folder into the plugins directory and restart the API and the Worker.</EmptyState>
      )}
      </Section>
    </>
  );
}
