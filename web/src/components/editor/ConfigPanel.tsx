"use client";

import { Button, Input, Label, Select } from "@/components/ui";
import type { Credential, FlowNode, NodeRun, NodeType } from "@/lib/types";
import { SchemaForm } from "./SchemaForm";

type Props = {
  node: FlowNode;
  meta?: NodeType;
  errors?: string[];
  run?: NodeRun;
  credentials: Credential[];
  readOnly: boolean;
  onChange: (node: FlowNode) => void;
  onDelete: () => void;
};

/** Right-hand panel for the selected node: name, parameters, credential, retry and timeout. */
export function ConfigPanel({ node, meta, errors, run, credentials, readOnly, onChange, onDelete }: Props) {
  const retry = node.retry ?? { maxAttempts: 0, backoffMs: 1000 };

  return (
    <aside className="w-80 shrink-0 space-y-4 overflow-y-auto border-l border-zinc-800 bg-zinc-900/40 p-4" data-testid="config-panel">
      <div>
        <p className="text-[11px] uppercase tracking-wide text-zinc-500">{meta?.name ?? node.type}</p>
        <p className="font-mono text-[11px] text-zinc-600">id: {node.id}</p>
        {meta?.description && <p className="mt-1 text-xs text-zinc-400">{meta.description}</p>}
      </div>

      {errors?.length ? (
        <div role="alert" className="rounded-md border border-rose-800 bg-rose-950/50 p-2 text-xs text-rose-300">{errors.join(" ")}</div>
      ) : null}

      <label className="block">
        <Label>Name</Label>
        <Input value={node.name} onChange={(e) => onChange({ ...node, name: e.target.value })} disabled={readOnly} />
      </label>

      {meta ? (
        <SchemaForm
          schema={meta.parametersSchema}
          value={node.parameters ?? {}}
          onChange={(parameters) => onChange({ ...node, parameters })}
          disabled={readOnly}
        />
      ) : (
        <p className="text-xs text-rose-400">Unknown node type. Is its plugin installed?</p>
      )}

      {!meta?.isTrigger && (
        <>
          <label className="block">
            <Label>Credential</Label>
            <Select
              value={node.credentialId ?? ""}
              onChange={(e) => onChange({ ...node, credentialId: e.target.value || null })}
              disabled={readOnly}
            >
              <option value="">None</option>
              {credentials.map((c) => <option key={c.id} value={c.id}>{c.name} ({c.type})</option>)}
            </Select>
          </label>

          <div className="grid grid-cols-3 gap-2">
            <label className="block">
              <Label>Retries</Label>
              <Input
                type="number" min={0} max={5} value={retry.maxAttempts} disabled={readOnly}
                onChange={(e) => onChange({ ...node, retry: { ...retry, maxAttempts: Number(e.target.value) } })}
              />
            </label>
            <label className="block">
              <Label>Backoff ms</Label>
              <Input
                type="number" min={0} value={retry.backoffMs} disabled={readOnly}
                onChange={(e) => onChange({ ...node, retry: { ...retry, backoffMs: Number(e.target.value) } })}
              />
            </label>
            <label className="block">
              <Label>Timeout ms</Label>
              <Input
                type="number" min={0} value={node.timeoutMs ?? ""} placeholder="default" disabled={readOnly}
                onChange={(e) => onChange({ ...node, timeoutMs: e.target.value ? Number(e.target.value) : null })}
              />
            </label>
          </div>
        </>
      )}

      {run && (
        <div className="space-y-2 border-t border-zinc-800 pt-3">
          <p className="text-xs font-medium text-zinc-400">Last run — {run.status} (attempt {run.attempt})</p>
          {run.error && <p className="text-xs text-rose-400">{run.error}</p>}
          <JsonBlock title="Input" value={run.input} />
          <JsonBlock title="Output" value={run.output} />
        </div>
      )}

      {!readOnly && <Button variant="danger" onClick={onDelete}>Delete node</Button>}
    </aside>
  );
}

export function JsonBlock({ title, value }: { title: string; value: unknown }) {
  return (
    <details className="text-xs" open>
      <summary className="cursor-pointer text-zinc-400">{title}</summary>
      <pre className="mt-1 max-h-60 overflow-auto rounded bg-zinc-950 p-2 text-[11px] text-zinc-300">
        {value === null || value === undefined ? "—" : JSON.stringify(value, null, 2)}
      </pre>
    </details>
  );
}
