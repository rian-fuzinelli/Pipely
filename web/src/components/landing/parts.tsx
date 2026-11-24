"use client";

import clsx from "clsx";
import { Check, Copy } from "lucide-react";
import { useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Highlighted, type Language } from "./highlight";

const mono = "font-mono text-[13px] leading-[1.6]";

/** Editable code: a transparent textarea over a highlighted <pre>, with line numbers and Tab that indents. */
export function CodeEditor({ value, onChange, language, label, minRows = 8 }: {
  value: string; onChange: (value: string) => void; language: Language; label: string; minRows?: number;
}) {
  const lines = Math.max(value.split("\n").length, minRows);
  const pre = useRef<HTMLPreElement>(null);

  function keepTabs(event: KeyboardEvent<HTMLTextAreaElement>) {
    if (event.key !== "Tab" || event.shiftKey) return;
    event.preventDefault();
    const target = event.currentTarget;
    const { selectionStart, selectionEnd } = target;
    onChange(`${value.slice(0, selectionStart)}  ${value.slice(selectionEnd)}`);
    requestAnimationFrame(() => target.setSelectionRange(selectionStart + 2, selectionStart + 2));
  }

  return (
    <div className="flex min-w-0 bg-paper">
      <div aria-hidden className={clsx(mono, "select-none border-r border-line bg-chalk/60 px-2 py-3 text-right text-ink-faint")}>
        {Array.from({ length: lines }, (_, i) => (
          <div key={i}>{i + 1}</div>
        ))}
      </div>
      <div className="relative min-w-0 flex-1">
        <pre ref={pre} aria-hidden className={clsx(mono, "pointer-events-none absolute inset-0 overflow-hidden whitespace-pre px-3 py-3 text-ink")}>
          <Highlighted code={value} language={language} />
          {"\n"}
        </pre>
        <textarea
          aria-label={label}
          spellCheck={false}
          autoCapitalize="off"
          autoComplete="off"
          value={value}
          rows={lines}
          wrap="off"
          onChange={(e) => onChange(e.target.value)}
          onKeyDown={keepTabs}
          onScroll={(e) => {
            if (pre.current) pre.current.scrollLeft = e.currentTarget.scrollLeft;
          }}
          className={clsx(
            mono,
            "relative block w-full resize-none overflow-x-auto whitespace-pre bg-transparent px-3 py-3 text-transparent caret-ink outline-none selection:bg-pipe/20",
          )}
        />
      </div>
    </div>
  );
}

/** Read-only highlighted code with a copy button. */
export function CodeBlock({ code, language, title }: { code: string; language: Language; title?: string }) {
  return (
    <figure className="min-w-0 overflow-hidden rounded-[var(--radius-fitting)] border border-line bg-paper">
      <figcaption className="flex items-center justify-between gap-3 border-b border-line bg-chalk/60 px-3 py-1.5 text-xs text-ink-soft">
        <span className="truncate font-mono">{title}</span>
        <CopyButton text={code} label={`Copy ${title ?? "code"}`} />
      </figcaption>
      <pre className={clsx(mono, "overflow-x-auto px-3 py-3 text-ink")}>
        <Highlighted code={code} language={language} />
      </pre>
    </figure>
  );
}

export function CopyButton({ text, label }: { text: string; label: string }) {
  const [state, setState] = useState<"idle" | "done" | "failed">("idle");

  async function copy() {
    try {
      await navigator.clipboard.writeText(text);
      setState("done");
    } catch {
      setState("failed");
    }
    setTimeout(() => setState("idle"), 1600);
  }

  return (
    <button
      type="button"
      onClick={() => void copy()}
      aria-label={label}
      className="inline-flex shrink-0 items-center gap-1 rounded px-1.5 py-0.5 text-xs text-ink-soft hover:bg-paper hover:text-ink"
    >
      {state === "done" ? <Check className="h-3.5 w-3.5 text-moss" aria-hidden /> : <Copy className="h-3.5 w-3.5" aria-hidden />}
      <span aria-live="polite">{state === "done" ? "Copied" : state === "failed" ? "Select and copy" : "Copy"}</span>
    </button>
  );
}

/** Accessible tabs: role=tablist, arrow keys move focus and selection. Panels are rendered by the caller. */
export function Tabs<T extends string>({ tabs, value, onChange, label, className }: {
  tabs: { id: T; label: ReactNode }[]; value: T; onChange: (id: T) => void; label: string; className?: string;
}) {
  const id = useId();

  function move(event: KeyboardEvent<HTMLButtonElement>, index: number) {
    const delta = event.key === "ArrowRight" ? 1 : event.key === "ArrowLeft" ? -1 : 0;
    if (!delta) return;
    event.preventDefault();
    const next = tabs[(index + delta + tabs.length) % tabs.length];
    onChange(next.id);
    document.getElementById(`${id}-${next.id}`)?.focus();
  }

  return (
    <div role="tablist" aria-label={label} className={clsx("flex gap-1 overflow-x-auto", className)}>
      {tabs.map((tab, index) => (
        <button
          key={tab.id}
          id={`${id}-${tab.id}`}
          type="button"
          role="tab"
          aria-selected={tab.id === value}
          tabIndex={tab.id === value ? 0 : -1}
          onClick={() => onChange(tab.id)}
          onKeyDown={(e) => move(e, index)}
          className={clsx(
            "shrink-0 whitespace-nowrap rounded-md px-3 py-1.5 text-sm transition-colors",
            tab.id === value ? "bg-paper font-medium text-ink shadow-[0_0_0_1px_var(--color-line)]" : "text-ink-soft hover:text-ink",
          )}
        >
          {tab.label}
        </button>
      ))}
    </div>
  );
}
