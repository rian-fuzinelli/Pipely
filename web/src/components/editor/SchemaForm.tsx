"use client";

import { useState } from "react";
import { Input, Label, Select, Textarea } from "@/components/ui";
import type { JsonSchema } from "@/lib/types";

const typeOf = (s: JsonSchema) => (Array.isArray(s.type) ? s.type.find((t) => t !== "null") : s.type) ?? "string";

const isExpression = (v: unknown) => typeof v === "string" && v.includes("{{");

type Props = {
  schema: JsonSchema;
  value: Record<string, unknown>;
  onChange: (value: Record<string, unknown>) => void;
  disabled?: boolean;
};

/**
 * Builds a node's parameter form from its JSON Schema. Any field may hold a `{{ }}` expression,
 * so numbers and booleans switch to a text box when the value is an expression.
 */
export function SchemaForm({ schema, value, onChange, disabled }: Props) {
  const properties = Object.entries(schema.properties ?? {});
  if (properties.length === 0) return <p className="text-[13px] text-ink-faint">This node has no parameters.</p>;

  const set = (key: string, v: unknown) => {
    const next = { ...value };
    if (v === undefined || v === "") delete next[key];
    else next[key] = v;
    onChange(next);
  };

  return (
    <div className="space-y-3">
      {properties.map(([key, prop]) => (
        <Field
          key={key}
          name={key}
          schema={prop}
          required={schema.required?.includes(key) ?? false}
          value={value[key]}
          onChange={(v) => set(key, v)}
          disabled={disabled}
        />
      ))}
      <p className="text-xs leading-relaxed text-ink-faint">
        Any field can read earlier data: <code className="rounded bg-pipe-wash px-1 font-mono text-pipe-deep">{"{{ $json.field }}"}</code> is
        the current item, <code className="rounded bg-pipe-wash px-1 font-mono text-pipe-deep">{"{{ $node['id or name'].json.x }}"}</code> reads
        the output of another node.
      </p>
    </div>
  );
}

function Field({ name, schema, required, value, onChange, disabled }: {
  name: string; schema: JsonSchema; required: boolean; value: unknown; onChange: (v: unknown) => void; disabled?: boolean;
}) {
  const type = typeOf(schema);
  const label = (
    <Label hint={required ? "required" : undefined}>{schema.title ?? name}</Label>
  );
  const help = schema.description && <p className="mt-1 text-xs text-ink-faint">{schema.description}</p>;
  const id = `param-${name}`;
  const title = schema.title ?? name;

  if (schema.enum && !isExpression(value)) {
    return (
      <label className="block" htmlFor={id}>
        {label}
        <Select id={id} aria-label={title} value={String(value ?? "")} onChange={(e) => onChange(e.target.value || undefined)} disabled={disabled}>
          <option value="">—</option>
          {schema.enum.map((o) => <option key={String(o)} value={String(o)}>{String(o)}</option>)}
        </Select>
        {help}
      </label>
    );
  }

  if (type === "boolean" && !isExpression(value)) {
    return (
      <label className="flex items-center gap-2 text-sm text-ink" htmlFor={id}>
        <input id={id} aria-label={title} type="checkbox" checked={value === true} onChange={(e) => onChange(e.target.checked)} disabled={disabled} />
        {schema.title ?? name}
      </label>
    );
  }

  if (type === "object" || type === "array") {
    return <JsonField id={id} title={title} label={label} help={help} value={value} onChange={onChange} disabled={disabled} />;
  }

  const multiline = schema.format === "textarea" || schema.format === "code" || ["body", "script", "code", "content", "message", "text"].includes(name);
  const asNumber = (type === "number" || type === "integer") && !isExpression(value);
  const text = value === undefined || value === null ? "" : String(value);
  const parse = (raw: string) => {
    if (!asNumber || raw === "" || raw.includes("{{")) return raw;
    const n = Number(raw);
    return Number.isNaN(n) ? raw : n;
  };

  return (
    <label className="block" htmlFor={id}>
      {label}
      {multiline ? (
        <Textarea id={id} aria-label={title} rows={5} className={isExpression(value) ? "bg-pipe-wash/40" : undefined} value={text} onChange={(e) => onChange(e.target.value)} disabled={disabled} />
      ) : (
        <Input id={id} aria-label={title} value={text} className={isExpression(value) ? "bg-pipe-wash/40 font-mono text-[13px] text-pipe-deep" : undefined} placeholder={schema.default !== undefined ? String(schema.default) : undefined} onChange={(e) => onChange(parse(e.target.value))} disabled={disabled} />
      )}
      {help}
    </label>
  );
}

function JsonField({ id, title, label, help, value, onChange, disabled }: {
  id: string; title: string; label: React.ReactNode; help: React.ReactNode; value: unknown; onChange: (v: unknown) => void; disabled?: boolean;
}) {
  const [text, setText] = useState(() => (value === undefined ? "" : JSON.stringify(value, null, 2)));
  const [invalid, setInvalid] = useState(false);

  return (
    <label className="block" htmlFor={id}>
      {label}
      <Textarea
        id={id}
        aria-label={title}
        rows={4}
        value={text}
        disabled={disabled}
        onChange={(e) => {
          setText(e.target.value);
          if (!e.target.value.trim()) {
            setInvalid(false);
            onChange(undefined);
            return;
          }
          try {
            onChange(JSON.parse(e.target.value));
            setInvalid(false);
          } catch {
            setInvalid(true);
          }
        }}
      />
      {invalid && <p className="mt-1 text-xs text-signal">This is not valid JSON yet. The last valid value is kept.</p>}
      {help}
    </label>
  );
}
