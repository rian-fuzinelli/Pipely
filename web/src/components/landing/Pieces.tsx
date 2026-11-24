"use client";

import clsx from "clsx";
import { Globe } from "lucide-react";
import { useEffect, useMemo, useRef, useState } from "react";
import { prefersReducedMotion, registerGsap } from "@/lib/cinema";
import { resolve, type Json } from "@/lib/engine/expressions";

const statuses = ["Queued", "Running", "Succeeded", "Failed"] as const;
type Status = (typeof statuses)[number];

const lamp: Record<Status, string> = {
  Queued: "bg-line",
  Running: "bg-water animate-lamp",
  Succeeded: "bg-moss",
  Failed: "bg-signal",
};

const frame: Record<Status, string> = {
  Queued: "border-ink/70",
  Running: "border-water ring-4 ring-water/15",
  Succeeded: "border-moss/70",
  Failed: "border-signal ring-4 ring-signal/10",
};

/**
 * A bento tile. It settles in on arrival, and on fine pointers it tilts a few degrees toward the cursor, like a card
 * on a table you lean over. The tilt lives on a wrapper, so it never fights the entrance transform.
 */
function Tile({ title, note, className, children }: { title: string; note: string; className?: string; children: React.ReactNode }) {
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const el = ref.current;
    if (!el || prefersReducedMotion() || !window.matchMedia("(hover: hover) and (pointer: fine)").matches) return;
    const { gsap } = registerGsap();
    gsap.set(el, { transformPerspective: 900 });
    const rx = gsap.quickTo(el, "rotationX", { duration: 0.5, ease: "power3.out" });
    const ry = gsap.quickTo(el, "rotationY", { duration: 0.5, ease: "power3.out" });
    const move = (e: PointerEvent) => {
      const r = el.getBoundingClientRect();
      ry(((e.clientX - r.left) / r.width - 0.5) * 6);
      rx(-((e.clientY - r.top) / r.height - 0.5) * 6);
    };
    const leave = () => {
      rx(0);
      ry(0);
    };
    el.addEventListener("pointermove", move);
    el.addEventListener("pointerleave", leave);
    return () => {
      el.removeEventListener("pointermove", move);
      el.removeEventListener("pointerleave", leave);
      gsap.set(el, { clearProps: "transform" });
    };
  }, []);

  return (
    <div ref={ref} className={clsx("min-w-0", className)}>
      <figure data-reveal="settle" className="flex h-full min-w-0 flex-col gap-4 rounded-[var(--radius-fitting)] border border-line bg-paper p-5 transition-shadow duration-300 hover:shadow-[0_22px_40px_-26px_rgba(29,42,47,0.45)]">
        <div className="min-h-0 flex-1">{children}</div>
        <figcaption>
          <span className="block text-sm font-semibold text-ink">{title}</span>
          <span className="block text-[13px] text-ink-soft">{note}</span>
        </figcaption>
      </figure>
    </div>
  );
}

/** Pieces of the real interface, working: a node in each state, an expression field, a run timeline, a schedule. */
export function Pieces() {
  const [status, setStatus] = useState<Status>("Running");

  return (
    <div className="grid gap-4 md:grid-cols-6" data-stagger="80">
      <Tile className="md:col-span-4" title="A node on the canvas" note="Its lamp and outline follow the run, live. Pick a state.">
        <div className="drafting flex flex-col items-center gap-5 rounded-md border border-line px-4 py-8">
          <div className={clsx("relative w-60 rounded-[var(--radius-fitting)] border-[1.5px] bg-paper transition-[border-color,box-shadow] duration-300", frame[status])}>
            <span aria-hidden className="absolute inset-y-0 left-0 w-1.5 rounded-l-[9px] bg-pipe" />
            <div className="flex items-start gap-2.5 py-2.5 pl-4 pr-3">
              <span aria-hidden className="mt-0.5 flex h-7 w-7 items-center justify-center rounded-md bg-pipe-wash text-pipe-deep">
                <Globe className="h-4 w-4" />
              </span>
              <span className="min-w-0 flex-1">
                <span className="block text-sm font-semibold text-ink">Check status page</span>
                <span className="block text-xs text-ink-faint">HTTP Request</span>
              </span>
              <span aria-hidden className={clsx("mt-1.5 h-2.5 w-2.5 rounded-full", lamp[status])} />
            </div>
            {status === "Failed" && (
              <div className="rounded-b-[9px] border-t border-signal/20 bg-signal-wash px-4 py-1.5 text-[11px] text-signal">
                503 Service Unavailable, after 3 attempts.
              </div>
            )}
          </div>
          <div role="radiogroup" aria-label="Node state" className="flex flex-wrap justify-center gap-1">
            {statuses.map((s) => (
              <button
                key={s}
                type="button"
                role="radio"
                aria-checked={s === status}
                onClick={() => setStatus(s)}
                className={clsx(
                  "inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-xs",
                  s === status ? "border-ink bg-paper font-medium text-ink" : "border-line bg-paper/70 text-ink-soft hover:text-ink",
                )}
              >
                <span aria-hidden className={clsx("h-2 w-2 rounded-full", lamp[s].replace(" animate-lamp", ""))} />
                {s}
              </button>
            ))}
          </div>
        </div>
      </Tile>

      <Tile className="md:col-span-2" title="One color, one meaning" note="The same lamps appear on nodes, runs and lists.">
        <ul className="space-y-2.5 text-sm">
          {[
            ["bg-brass", "Trigger, or paused"],
            ["bg-pipe", "Action, connection"],
            ["bg-water", "Running now"],
            ["bg-moss", "Succeeded"],
            ["bg-signal", "Failed"],
          ].map(([color, label]) => (
            <li key={label} className="flex items-center gap-2.5 text-ink">
              <span aria-hidden className={clsx("h-3 w-3 rounded-full", color)} />
              {label}
            </li>
          ))}
        </ul>
      </Tile>

      <Tile className="md:col-span-3" title="Expression fields" note="Type an expression; it resolves against the sample item as you type.">
        <ExpressionField />
      </Tile>

      <Tile className="md:col-span-3" title="A run, node by node" note="The history keeps the order, the attempt count and each node's data.">
        <ol className="relative space-y-1">
          <span aria-hidden className="absolute bottom-3 left-[7px] top-3 w-[3px] rounded-full bg-line" />
          {[
            ["webhook1", "Succeeded", "bg-moss", "2 ms"],
            ["set1", "Succeeded", "bg-moss", "1 ms"],
            ["script1", "Succeeded", "bg-moss", "141 ms"],
            ["webhook2", "Failed", "bg-signal", "attempt 2"],
          ].map(([id, s, color, note]) => (
            <li key={id} className="relative flex items-center gap-3 py-1.5 text-sm">
              <span className="relative z-10 flex h-4 w-4 items-center justify-center rounded-full bg-paper">
                <span aria-hidden className={clsx("h-3 w-3 rounded-full", color)} />
              </span>
              <span className="flex-1 font-medium text-ink">{id}</span>
              <span className="text-[13px] text-ink-faint">{note}</span>
              <span className="w-20 text-right text-[13px] text-ink-soft">{s}</span>
            </li>
          ))}
        </ol>
      </Tile>
    </div>
  );
}

const sample = { name: "invoice-0412.pdf", size: 182400, tags: ["finance"] };

function ExpressionField() {
  const [text, setText] = useState("{{ $json.name.replace('.pdf', '') }} is {{ Math.round($json.size / 1000) }} kB");
  const result = useMemo((): { value?: Json; error?: string } => {
    try {
      return { value: resolve({ v: text }, { json: sample, nodes: {}, executionId: "demo", now: new Date() }).v };
    } catch (e) {
      return { error: e instanceof Error ? e.message : String(e) };
    }
  }, [text]);

  return (
    <div className="space-y-3">
      <pre className="overflow-x-auto rounded-md bg-chalk px-3 py-2 font-mono text-xs text-ink-soft">$json = {JSON.stringify(sample)}</pre>
      <label className="block">
        <span className="mb-1 block text-[13px] font-medium text-ink-soft">Message</span>
        <input
          value={text}
          onChange={(e) => setText(e.target.value)}
          spellCheck={false}
          className="w-full rounded-md border border-line-strong bg-pipe-wash/40 px-2.5 py-1.5 font-mono text-[13px] text-pipe-deep outline-none focus:border-pipe focus:ring-2 focus:ring-pipe/15"
        />
      </label>
      <p aria-live="polite" className="min-h-6 break-words font-mono text-[13px]" data-testid="expression-result">
        {result.error ? (
          <span className="text-signal">{result.error}</span>
        ) : (
          <span className="text-ink">
            <span className="text-ink-faint">→ </span>
            {JSON.stringify(result.value)}
          </span>
        )}
      </p>
    </div>
  );
}
