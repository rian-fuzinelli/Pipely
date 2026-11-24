"use client";

import clsx from "clsx";
import { Trash2, X } from "lucide-react";
import type { ReactNode } from "react";
import { Badge, Button, Input, Label, Select } from "@/components/ui";
import type { Credential, FlowNode, NodeRun, NodeType } from "@/lib/types";
import { nodeIcon } from "./icons";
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
  onClose: () => void;
};

function Group({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="space-y-3 border-t border-line px-4 py-4">
      <h3 className="text-[13px] font-semibold text-ink">{title}</h3>
      {children}
    </section>
  );
}

/** The inspector for the selected node: name, parameters, credential, retry and timeout, last run. */
export function ConfigPanel({ node, meta, errors, run, credentials, readOnly, onChange, onDelete, onClose }: Props) {
  const retry = node.retry ?? { maxAttempts: 0, backoffMs: 1000 };
  const Icon = nodeIcon(meta?.icon);

  return (
    <aside className="flex w-full animate-panel flex-col overflow-y-auto border-l border-line bg-paper md:w-[340px] md:shrink-0" data-testid="config-panel">
      <header className="sticky top-0 z-10 flex items-start gap-3 bg-paper px-4 pb-3 pt-4">
        <span
          aria-hidden
          className={clsx(
            "flex h-9 w-9 shrink-0 items-center justify-center rounded-lg",
            meta?.isTrigger ? "bg-brass-wash text-brass" : "bg-pipe-wash text-pipe-deep",
          )}
        >
          <Icon className="h-5 w-5" />
        </span>
        <div className="min-w-0 flex-1">
          <p className="text-sm font-semibold text-ink">{meta?.name ?? node.type}</p>
          <p className="text-xs text-ink-faint">
            id: <code className="font-mono text-ink-soft">{node.id}</code>
          </p>
        </div>
        <button onClick={onClose} aria-label="Close inspector" className="rounded-md p-1 text-ink-soft hover:bg-chalk hover:text-ink">
          <X className="h-4 w-4" />
        </button>
      </header>

      {meta?.description && <p className="px-4 pb-4 text-[13px] leading-relaxed text-ink-soft">{meta.description}</p>}

      {errors?.length ? (
        <div role="alert" className="mx-4 mb-4 rounded-md border border-signal/30 bg-signal-wash px-3 py-2 text-[13px] text-signal">
          {errors.join(" ")}
        </div>
      ) : null}

      <Group title="Parameters">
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
          <p className="text-[13px] text-signal">This node type is unknown. Install its plugin, or replace the node.</p>
        )}
      </Group>

      {!meta?.isTrigger && (
        <Group title="Credential and reliability">
          <label className="block">
            <Label>Credential</Label>
            <Select value={node.credentialId ?? ""} onChange={(e) => onChange({ ...node, credentialId: e.target.value || null })} disabled={readOnly}>
              <option value="">None</option>
              {credentials.map((c) => (
                <option key={c.id} value={c.id}>{c.name} ({c.type})</option>
              ))}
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
                type="number" min={0} value={node.timeoutMs ?? ""} placeholder="5 min" disabled={readOnly}
                onChange={(e) => onChange({ ...node, timeoutMs: e.target.value ? Number(e.target.value) : null })}
              />
            </label>
          </div>
          <p className="text-xs text-ink-faint">A failed attempt is retried after the backoff, which doubles each time.</p>
        </Group>
      )}

      {run && (
        <Group title="Last run">
          <div className="flex items-center gap-2 text-[13px] text-ink-soft">
            <Badge status={run.status} />
            {run.attempt > 1 && <span>attempt {run.attempt}</span>}
          </div>
          {run.error && <p className="text-[13px] text-signal">{run.error}</p>}
          <JsonBlock title="Input" value={run.input} />
          <JsonBlock title="Output" value={run.output} />
        </Group>
      )}

      {!readOnly && (
        <div className="mt-auto border-t border-line px-4 py-4">
          <Button variant="danger" onClick={onDelete}>
            <Trash2 className="h-4 w-4" aria-hidden />
            Delete node
          </Button>
        </div>
      )}
    </aside>
  );
}

export function JsonBlock({ title, value }: { title: string; value: unknown }) {
  const empty = value === null || value === undefined;
  const count = Array.isArray(value) ? value.length : null;

  return (
    <details className="group min-w-0 rounded-md border border-line" open>
      <summary className="flex cursor-pointer items-center justify-between px-3 py-1.5 text-[13px] font-medium text-ink-soft hover:text-ink">
        {title}
        {count !== null && <span className="text-xs font-normal text-ink-faint">{count === 1 ? "1 item" : `${count} items`}</span>}
      </summary>
      <pre className="max-h-64 overflow-auto border-t border-line bg-chalk px-3 py-2 font-mono text-xs leading-relaxed text-ink">
        {empty ? "—" : JSON.stringify(value, null, 2)}
      </pre>
    </details>
  );
}
