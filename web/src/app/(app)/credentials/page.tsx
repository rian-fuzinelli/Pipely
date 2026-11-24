"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { Button, ErrorText, Input, Label, PageHeader, Select, Table, Td } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { useCan } from "@/lib/auth";
import type { Credential } from "@/lib/types";

type FieldSpec = { key: string; label: string; secret?: boolean; kind?: "number" | "boolean" };

/** Field sets understood by the built-in nodes (HTTP auth, SMTP, outgoing webhooks). */
const templates: Record<string, { label: string; fields: FieldSpec[] }> = {
  bearer: { label: "HTTP bearer token", fields: [{ key: "token", label: "Token", secret: true }] },
  basic: { label: "HTTP basic auth", fields: [{ key: "username", label: "Username" }, { key: "password", label: "Password", secret: true }] },
  header: { label: "HTTP header", fields: [{ key: "name", label: "Header name" }, { key: "value", label: "Header value", secret: true }] },
  smtp: {
    label: "SMTP server",
    fields: [
      { key: "host", label: "Host" },
      { key: "port", label: "Port", kind: "number" },
      { key: "enableSsl", label: "Use TLS", kind: "boolean" },
      { key: "username", label: "Username" },
      { key: "password", label: "Password", secret: true },
      { key: "from", label: "From address" },
    ],
  },
  webhook: { label: "Webhook URL (Discord, Slack, generic)", fields: [{ key: "url", label: "URL", secret: true }] },
};

function toData(type: string, values: Record<string, string>) {
  const data: Record<string, unknown> = {};
  for (const f of templates[type].fields) {
    const v = values[f.key];
    if (f.kind === "boolean") data[f.key] = v === "true";
    else if (v === undefined || v === "") continue;
    else data[f.key] = f.kind === "number" ? Number(v) : v;
  }
  return data;
}

export default function CredentialsPage() {
  const canEdit = useCan("Editor");
  const queryClient = useQueryClient();
  const credentials = useQuery({ queryKey: ["credentials"], queryFn: () => api.get<Credential[]>("/credentials") });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ["credentials"] });

  const [form, setForm] = useState<{ id?: string; name: string; type: string; values: Record<string, string> } | null>(null);

  const save = useMutation({
    mutationFn: () => {
      const data = toData(form!.type, form!.values);
      return form!.id
        ? api.put(`/credentials/${form!.id}`, { name: form!.name, data: Object.keys(form!.values).length ? data : null })
        : api.post("/credentials", { name: form!.name, type: form!.type, data });
    },
    onSuccess: () => {
      setForm(null);
      void refresh();
    },
  });
  const remove = useMutation({ mutationFn: (id: string) => api.del(`/credentials/${id}`), onSettled: refresh });

  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    save.mutate();
  };

  return (
    <>
      <PageHeader title="Credentials" description="Passwords, tokens and webhook URLs that nodes use. They're encrypted, and never shown again after you save them.">
        {canEdit && <Button variant="primary" onClick={() => setForm({ name: "", type: "bearer", values: {} })}>New credential</Button>}
      </PageHeader>
      <ErrorText>{[credentials.error, remove.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>

      {form && (
        <form onSubmit={onSubmit} className="mb-8 max-w-lg space-y-4 rounded-[var(--radius-fitting)] border border-line bg-paper p-5 animate-panel">
          <label className="block">
            <Label>Name</Label>
            <Input required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          </label>
          <label className="block">
            <Label>Type</Label>
            <Select value={form.type} disabled={!!form.id} onChange={(e) => setForm({ ...form, type: e.target.value, values: {} })}>
              {Object.entries(templates).map(([k, t]) => <option key={k} value={k}>{t.label}</option>)}
              {!templates[form.type] && <option value={form.type}>{form.type}</option>}
            </Select>
          </label>
          {templates[form.type]?.fields.map((f) => (
            <label key={f.key} className="block">
              <Label hint={form.id ? "leave all blank to keep the stored secret" : undefined}>{f.label}</Label>
              {f.kind === "boolean" ? (
                <Select value={form.values[f.key] ?? "true"} onChange={(e) => setForm({ ...form, values: { ...form.values, [f.key]: e.target.value } })}>
                  <option value="true">Yes</option>
                  <option value="false">No</option>
                </Select>
              ) : (
                <Input
                  type={f.secret ? "password" : f.kind === "number" ? "number" : "text"}
                  autoComplete="off"
                  value={form.values[f.key] ?? ""}
                  onChange={(e) => setForm({ ...form, values: { ...form.values, [f.key]: e.target.value } })}
                />
              )}
            </label>
          ))}
          <ErrorText>{save.error && errorText(save.error)}</ErrorText>
          <div className="flex gap-2">
            <Button variant="primary" type="submit" disabled={save.isPending}>Save</Button>
            <Button type="button" onClick={() => setForm(null)}>Cancel</Button>
          </div>
        </form>
      )}

      <Table head={["Name", "Type", "Fields", ""]}>
        {credentials.data?.map((c) => (
          <tr key={c.id} data-testid="credential-row">
            <Td className="font-medium">{c.name}</Td>
            <Td>{templates[c.type]?.label ?? c.type}</Td>
            <Td className="text-[13px] text-ink-soft">{c.fields.join(", ")}</Td>
            <Td className="space-x-1 whitespace-nowrap text-right">
              {canEdit && (
                <>
                  <Button onClick={() => setForm({ id: c.id, name: c.name, type: c.type, values: {} })}>Edit</Button>
                  <Button variant="danger" onClick={() => confirm(`Delete "${c.name}"?`) && remove.mutate(c.id)}>Delete</Button>
                </>
              )}
            </Td>
          </tr>
        ))}
      </Table>
    </>
  );
}
