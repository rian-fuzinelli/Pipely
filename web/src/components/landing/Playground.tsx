"use client";

import clsx from "clsx";
import { Pencil, Play, RotateCcw, Split, Table2 } from "lucide-react";
import { useEffect, useRef, useState, type ReactNode } from "react";
import type { JsonObject } from "@/lib/engine/expressions";
import type { PlaygroundResult } from "@/lib/engine/nodes";
import { examples } from "./examples";
import { CodeEditor, Tabs } from "./parts";
import type { WorkerRequest, WorkerResponse } from "./playground.worker";

type Part = "items" | "set" | "when";
type Outcome =
  | { kind: "idle" }
  | { kind: "running" }
  | { kind: "done"; result: PlaygroundResult }
  | { kind: "error"; part: Part | null; message: string };

/** The Worker's limit: an expression that runs longer than this fails, as in the engine. */
const TIME_LIMIT_MS = 1000;

const parts: { id: Part; title: string; file: string; icon: typeof Table2; trigger?: boolean }[] = [
  { id: "items", title: "Items", file: "items.json", icon: Table2, trigger: true },
  { id: "set", title: "Set", file: "set.parameters.json", icon: Pencil },
  { id: "when", title: "If", file: "if.parameters.json", icon: Split },
];

function parse(text: string, what: string): { value?: unknown; error?: string } {
  try {
    return { value: JSON.parse(text) };
  } catch (e) {
    return { error: `${what} is not valid JSON: ${e instanceof Error ? e.message : String(e)}` };
  }
}

function runInWorker(request: WorkerRequest): Promise<WorkerResponse> {
  return new Promise((resolve) => {
    const worker = new Worker(new URL("./playground.worker.ts", import.meta.url));
    const timer = setTimeout(() => {
      worker.terminate();
      resolve({ ok: false, nodeId: null, message: `An expression ran longer than ${TIME_LIMIT_MS / 1000} s and was stopped.` });
    }, TIME_LIMIT_MS);
    worker.onmessage = (event: MessageEvent<WorkerResponse>) => {
      clearTimeout(timer);
      worker.terminate();
      resolve(event.data);
    };
    worker.postMessage(request);
  });
}

export function Playground() {
  const [exampleId, setExampleId] = useState(examples[0].id);
  const example = examples.find((e) => e.id === exampleId)!;
  const [texts, setTexts] = useState<Record<Part, string>>({ items: example.items, set: example.set, when: example.when });
  const [part, setPart] = useState<Part>("set");
  const [outcome, setOutcome] = useState<Outcome>({ kind: "idle" });
  // Bumped whenever an example is (re)loaded; each load runs the flow once, so the outlets are never empty.
  const [loads, setLoads] = useState(0);
  const runs = useRef(0);
  // Items visibly flow through the pipes for a moment after each run: the one moving thing on the page.
  const [flowing, setFlowing] = useState(false);

  const pristine = texts.items === example.items && texts.set === example.set && texts.when === example.when;

  const choose = (id: string) => {
    const next = examples.find((e) => e.id === id)!;
    setExampleId(id);
    setTexts({ items: next.items, set: next.set, when: next.when });
    setLoads((n) => n + 1);
  };

  const restore = () => {
    setTexts({ items: example.items, set: example.set, when: example.when });
    setLoads((n) => n + 1);
  };

  async function run() {
    const items = parse(texts.items, "Items");
    const set = parse(texts.set, "Set parameters");
    const when = parse(texts.when, "If parameters");
    const bad = (["items", "set", "when"] as Part[]).find((p, i) => [items, set, when][i].error);
    if (bad) {
      setOutcome({ kind: "error", part: bad, message: [items, set, when][["items", "set", "when"].indexOf(bad)].error! });
      return;
    }
    if (!Array.isArray(items.value) || items.value.some((i) => i === null || typeof i !== "object" || Array.isArray(i))) {
      setOutcome({ kind: "error", part: "items", message: "Items must be a JSON array of objects, one object per item." });
      return;
    }

    const ticket = ++runs.current;
    setOutcome({ kind: "running" });
    const response = await runInWorker({
      items: items.value as JsonObject[],
      set: set.value as JsonObject,
      if: when.value as JsonObject,
      executionId: crypto.randomUUID(),
      now: new Date().toISOString(),
    });
    if (ticket !== runs.current) return;
    if (response.ok) {
      setFlowing(true);
      setTimeout(() => setFlowing(false), 900);
    }
    setOutcome(
      response.ok
        ? { kind: "done", result: response.result }
        : { kind: "error", part: response.nodeId === "set" ? "set" : response.nodeId === "if" ? "when" : null, message: response.message },
    );
  }

  useEffect(() => {
    void run();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [loads]);

  const active = parts.find((p) => p.id === part)!;
  const lamp = (p: Part) =>
    outcome.kind === "running" ? "running" : outcome.kind === "error" && outcome.part === p ? "failed" : outcome.kind === "done" ? "ok" : "idle";

  return (
    <div className="overflow-hidden rounded-[14px] border-[1.5px] border-ink bg-chalk">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-line bg-chalk px-3 py-2">
        <Tabs label="Playground examples" tabs={examples.map((e) => ({ id: e.id, label: e.tab }))} value={exampleId} onChange={choose} />
        <div className="flex gap-2">
          <button
            type="button"
            onClick={restore}
            disabled={pristine}
            className="press inline-flex h-8 items-center gap-1.5 rounded-md border border-line-strong bg-paper px-3 text-sm text-ink hover:bg-chalk disabled:opacity-45"
          >
            <RotateCcw className="h-3.5 w-3.5" aria-hidden />
            Restore
          </button>
          <button
            type="button"
            onClick={() => void run()}
            className="press press-lift inline-flex h-8 items-center gap-1.5 rounded-md bg-pipe px-3 text-sm font-medium text-white hover:bg-pipe-deep"
          >
            <Play className="h-3.5 w-3.5" aria-hidden />
            Run
          </button>
        </div>
      </div>

      {/* The schematic: three fittings joined by pipes; click one to edit it. */}
      <div className="drafting border-b border-line px-4 py-6">
        <p className="mb-4 max-w-[70ch] text-sm text-ink-soft">{example.summary}</p>
        <div className="flex items-center gap-0 overflow-x-auto pb-1" role="group" aria-label="Flow: Items, then Set, then If">
          {parts.map((p, i) => (
            <div key={p.id} className="flex shrink-0 items-center">
              {i > 0 && <Pipe flowing={flowing} carried={outcome.kind === "done"} />}
              <button
                type="button"
                onClick={() => setPart(p.id)}
                aria-pressed={part === p.id}
                className={clsx(
                  "press relative flex w-40 items-center gap-2.5 rounded-[var(--radius-fitting)] border-[1.5px] bg-paper py-2.5 pl-4 pr-3 text-left",
                  part === p.id ? "border-ink ring-4 ring-pipe/20" : "border-ink/60 hover:border-ink",
                  lamp(p.id) === "failed" && "border-signal ring-4 ring-signal/10",
                )}
              >
                <span aria-hidden className={clsx("absolute inset-y-0 left-0 w-1.5 rounded-l-[9px]", p.trigger ? "bg-brass" : "bg-pipe")} />
                <p.icon aria-hidden className={clsx("h-4 w-4 shrink-0", p.trigger ? "text-brass" : "text-pipe-deep")} />
                <span className="min-w-0 flex-1">
                  <span className="block text-sm font-semibold text-ink">{p.title}</span>
                  <span className="block font-mono text-[11px] text-ink-faint">id: {p.id === "when" ? "if" : p.id}</span>
                </span>
                <Lamp state={lamp(p.id)} />
              </button>
            </div>
          ))}
          <Pipe flowing={flowing} carried={outcome.kind === "done"} split />
          <div className="flex shrink-0 flex-col gap-2 text-xs">
            <Outlet label={`true → ${example.trueLabel}`} count={outcome.kind === "done" ? outcome.result.ports.true.length : null} />
            <Outlet label={`false → ${example.falseLabel}`} count={outcome.kind === "done" ? outcome.result.ports.false.length : null} />
          </div>
        </div>
      </div>

      <div className="grid lg:grid-cols-2">
        <div className="min-w-0 border-b border-line lg:border-b-0 lg:border-r">
          <div className="flex items-center justify-between border-b border-line bg-chalk/60 px-3 py-1.5 text-xs text-ink-soft">
            <span className="font-mono">{active.file}</span>
            <span>Editing {active.title}</span>
          </div>
          <CodeEditor
            label={`${active.title} ${active.id === "items" ? "(JSON array)" : "parameters (JSON)"}`}
            language="json"
            value={texts[part]}
            onChange={(v) => setTexts((t) => ({ ...t, [part]: v }))}
            minRows={14}
          />
        </div>

        <div className="min-w-0 bg-paper" aria-live="polite" aria-busy={outcome.kind === "running"} data-testid="playground-result">
          <div className="flex items-center justify-between border-b border-line bg-chalk/60 px-3 py-1.5 text-xs text-ink-soft">
            <span>Result</span>
            <span>{outcome.kind === "done" ? `${outcome.result.set.length} items through Set` : ""}</span>
          </div>
          <div className="max-h-[26rem] space-y-4 overflow-auto p-4">
            {outcome.kind === "idle" && <p className="text-sm text-ink-soft">Press Run to send the items through the flow.</p>}
            {outcome.kind === "running" && <p className="text-sm text-water">Running…</p>}
            {outcome.kind === "error" && (
              <div role="alert" className="rounded-md border border-signal/30 bg-signal-wash px-3 py-2 text-sm text-signal">
                <p className="font-medium">
                  {outcome.part ? `${parts.find((p) => p.id === outcome.part)!.title} failed` : "The run failed"}
                </p>
                <p className="mt-1 break-words font-mono text-xs">{outcome.message}</p>
              </div>
            )}
            {outcome.kind === "done" && (
              <>
                <Port title={`true → ${example.trueLabel}`} items={outcome.result.ports.true} tone="moss" />
                <Port title={`false → ${example.falseLabel}`} items={outcome.result.ports.false} tone="ink" />
              </>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

function Lamp({ state }: { state: "idle" | "running" | "ok" | "failed" }) {
  return (
    <span
      aria-hidden
      className={clsx(
        "h-2.5 w-2.5 shrink-0 rounded-full",
        state === "running" && "animate-lamp bg-water",
        state === "ok" && "bg-moss",
        state === "failed" && "bg-signal",
        state === "idle" && "bg-line",
      )}
    />
  );
}

function Pipe({ flowing, carried, split }: { flowing: boolean; carried: boolean; split?: boolean }) {
  return (
    <span aria-hidden className={clsx("relative block h-[6px] shrink-0 rounded-full", split ? "w-8" : "w-10", carried ? "bg-pipe" : "bg-line-strong")}>
      {flowing && <span className="pipe-stream absolute inset-0 rounded-full" />}
    </span>
  );
}

function Outlet({ label, count }: { label: string; count: number | null }) {
  return (
    <span className="inline-flex items-center gap-2 whitespace-nowrap rounded-full border border-line bg-paper px-2.5 py-1 text-ink-soft">
      <span className="font-medium text-ink">{label}</span>
      <span className="tabular-nums" data-testid="outlet-count">{count === null ? "–" : `${count} ${count === 1 ? "item" : "items"}`}</span>
    </span>
  );
}

function Port({ title, items, tone }: { title: string; items: JsonObject[]; tone: "moss" | "ink" }): ReactNode {
  return (
    <section>
      <h3 className={clsx("mb-1.5 text-[13px] font-semibold", tone === "moss" ? "text-moss" : "text-ink")}>
        {title} <span className="font-normal text-ink-faint">({items.length})</span>
      </h3>
      <pre className="overflow-x-auto rounded-md border border-line bg-chalk px-3 py-2 font-mono text-xs leading-relaxed text-ink">
        {items.length ? JSON.stringify(items, null, 2) : "No items took this outlet."}
      </pre>
    </section>
  );
}
