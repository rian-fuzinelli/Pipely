"use client";

import clsx from "clsx";
import { useEffect, useRef, useState } from "react";
import { prefersReducedMotion, registerGsap } from "@/lib/cinema";

/**
 * The page's peak. The screen holds while scrolling assembles a flow on drafting paper: a trigger appears, the steps
 * drop in and their pipes draw, the flow runs (an item travels the pipes, lamps light, If takes the true branch, the
 * false branch stays dark), the schedule badge says it repeats, and the drawing settles as the playground takes over.
 *
 * One timeline, scrubbed by scroll (GSAP ScrollTrigger, pinned). Desktop and phone have their own layout of the same
 * flow (gsap.matchMedia builds one timeline per layout). Without motion (reduced motion or no JavaScript) the act is
 * an ordinary section showing the finished flow and all four captions.
 */
type NodeId = "cron" | "http" | "if" | "email" | "csv";
type Variant = {
  name: string;
  viewBox: string;
  h: number;
  nodes: Record<NodeId, { x: number; y: number; w: number }>;
  pipes: [NodeId, string][];
  route: string;
  /** Fraction of the route at which the item leaves each node, so its lamp lights as the item comes out. */
  exits: { http: number; if: number };
  labels: { true: [number, number]; false: [number, number] };
  badge: { left: string; top: string };
  out: { left: string; top: string; width: string };
};

const nodeText: Record<NodeId, { title: string; kind: string; trigger?: boolean }> = {
  cron: { title: "Every 15 min", kind: "Schedule", trigger: true },
  http: { title: "Check status", kind: "HTTP Request" },
  if: { title: "Is it down?", kind: "If" },
  email: { title: "Email ops", kind: "Email" },
  csv: { title: "Log a row", kind: "CSV" },
};

const wide: Variant = {
  name: "wide",
  viewBox: "0 0 900 470",
  h: 64,
  nodes: {
    cron: { x: 20, y: 180, w: 170 },
    http: { x: 250, y: 180, w: 170 },
    if: { x: 480, y: 180, w: 170 },
    email: { x: 710, y: 60, w: 170 },
    csv: { x: 710, y: 300, w: 170 },
  },
  pipes: [
    ["http", "M190 212 L250 212"],
    ["if", "M420 212 L480 212"],
    ["email", "M650 212 C680 212 680 92 710 92"],
    ["csv", "M650 240 C680 240 680 332 710 332"],
  ],
  route: "M190 212 L650 212 C680 212 680 92 710 92",
  exits: { http: 0.38, if: 0.75 },
  labels: { true: [672, 82], false: [672, 352] },
  badge: { left: "2%", top: "26%" },
  out: { left: "2%", top: "72%", width: "42%" },
};

const narrow: Variant = {
  name: "narrow",
  viewBox: "0 0 360 620",
  h: 56,
  nodes: {
    cron: { x: 80, y: 10, w: 200 },
    http: { x: 80, y: 130, w: 200 },
    if: { x: 80, y: 250, w: 200 },
    email: { x: 8, y: 420, w: 160 },
    csv: { x: 192, y: 420, w: 160 },
  },
  pipes: [
    ["http", "M180 66 L180 130"],
    ["if", "M180 186 L180 250"],
    ["email", "M160 306 C160 360 88 360 88 420"],
    ["csv", "M220 306 C220 360 272 360 272 420"],
  ],
  route: "M180 66 L180 296 L160 306 C160 360 88 360 88 420",
  exits: { http: 0.31, if: 0.66 },
  labels: { true: [96, 412], false: [234, 412] },
  badge: { left: "54%", top: "11.5%" },
  out: { left: "2%", top: "83%", width: "96%" },
};

const captions = [
  { title: "Start with what happens.", text: "A schedule, a new file, a webhook. One trigger starts every flow." },
  { title: "Draw the steps.", text: "Each node does one job. Connect them, and items flow from one to the next." },
  { title: "Run it.", text: "Items move through the pipes. If sends each one down the right branch, and every node keeps what it received and returned." },
  { title: "Let it run.", text: "Publish it and Pipely runs it every 15 minutes, with the history of every run." },
];

function Flow({ v, className }: { v: Variant; className?: string }) {
  return (
    <div className={clsx("asm-variant relative w-full", className)} data-variant={v.name}>
      <svg viewBox={v.viewBox} className="asm-stage relative block h-auto w-full overflow-visible">
        {/* The pencil sketch: where each step will go. The finished drawing covers it as the flow comes together. */}
        <g className="asm-sketch" fill="none" stroke="var(--color-line-strong)" strokeWidth="1.5" strokeDasharray="5 6">
          {v.pipes.map(([to, d]) => (
            <path key={to} d={d} />
          ))}
          {(Object.keys(v.nodes) as NodeId[]).map((id) => (
            <rect key={id} x={v.nodes[id].x} y={v.nodes[id].y} width={v.nodes[id].w} height={v.h} rx="11" />
          ))}
        </g>
        {/* Pipes are drawn first, then the item travelling them, then the nodes, so the item passes behind nodes. */}
        <g fill="none" strokeLinecap="round" strokeWidth="6">
          {v.pipes.map(([to, d]) => (
            <path key={to} className="asm-pipe" data-to={to} d={d} pathLength={1} stroke="var(--color-line-strong)" strokeDasharray="1" />
          ))}
          <path className="asm-carried" d={v.route} pathLength={1} stroke="var(--color-pipe)" strokeDasharray="1" strokeDashoffset="0" />
        </g>
        <path id={`asm-route-${v.name}`} className="asm-route" d={v.route} fill="none" stroke="none" />
        <g className="asm-item" opacity="0">
          <circle r="12" fill="var(--color-water)" opacity="0.2" />
          <circle r="7" fill="var(--color-water)" stroke="var(--color-paper)" strokeWidth="2" />
        </g>

        {(Object.keys(v.nodes) as NodeId[]).map((id) => {
          const n = v.nodes[id];
          const t = nodeText[id];
          return (
            <g key={id} className="asm-node" data-node={id}>
              <g transform={`translate(${n.x} ${n.y})`}>
                <rect width={n.w} height={v.h} rx="11" fill="var(--color-paper)" stroke="var(--color-ink)" strokeWidth="1.6" />
                <rect width="7" height={v.h} rx="3.5" fill={t.trigger ? "var(--color-brass)" : "var(--color-pipe)"} />
                <text x="20" y={v.h / 2 - 3} fontSize="15" fontWeight="600" fill="var(--color-ink)" fontFamily="var(--font-sans)">{t.title}</text>
                <text x="20" y={v.h / 2 + 15} fontSize="12" fill="var(--color-ink-faint)" fontFamily="var(--font-sans)">{t.kind}</text>
                <circle cx={n.w - 18} cy="18" r="6" fill="var(--color-line)" />
                <circle className="asm-ring" data-node={id} cx={n.w - 18} cy="18" r="11" fill="none" stroke="var(--color-water)" strokeWidth="2.5" opacity="0" />
                <circle className="asm-lamp" data-node={id} cx={n.w - 18} cy="18" r="6" fill="var(--color-moss)" />
              </g>
            </g>
          );
        })}

        <text className="asm-label-true" x={v.labels.true[0]} y={v.labels.true[1]} fontSize="12" fontWeight="600" fill="var(--color-moss)" fontFamily="var(--font-sans)">true</text>
        <text className="asm-label-false" x={v.labels.false[0]} y={v.labels.false[1]} fontSize="12" fill="var(--color-ink-faint)" fontFamily="var(--font-sans)">false</text>
      </svg>

      <div className="asm-badge absolute inline-flex items-center gap-1.5 rounded-full border border-brass/40 bg-brass-wash px-2.5 py-1 text-xs font-medium text-brass" style={v.badge}>
        <span aria-hidden className="h-1.5 w-1.5 rounded-full bg-brass" />
        Repeats every 15 minutes
      </div>
      <div className="asm-out absolute rounded-[var(--radius-fitting)] border border-line bg-paper px-4 py-3 shadow-[0_18px_30px_-18px_rgba(29,42,47,0.45)]" style={v.out}>
        <p className="text-[11px] text-ink-faint">Email to ops@example.test</p>
        <p className="mt-0.5 text-sm font-medium text-ink">Health check failed with 503</p>
      </div>
    </div>
  );
}

export function Assembly() {
  const root = useRef<HTMLElement>(null);
  const [step, setStep] = useState(3);

  useEffect(() => {
    const el = root.current;
    if (!el || prefersReducedMotion()) return;
    const { gsap } = registerGsap();
    setStep(0);

    const mm = gsap.matchMedia();
    const build = (variant: string) => {
      const scope = el.querySelector<HTMLElement>(`[data-variant="${variant}"]`)!;
      const q = gsap.utils.selector(scope);
      const v = variant === "wide" ? wide : narrow;
      const node = (id: NodeId) => q(`.asm-node[data-node="${id}"]`);
      const lamp = (id: NodeId) => q(`.asm-lamp[data-node="${id}"]`);
      const ring = (id: NodeId) => q(`.asm-ring[data-node="${id}"]`);
      const pipe = (to: NodeId) => q(`.asm-pipe[data-to="${to}"]`);
      const caption = (i: number) => el.querySelectorAll<HTMLElement>(".asm-caption")[i];

      // Starting state: an empty sheet and the first caption.
      gsap.set(q('.asm-node:not([data-node="cron"])'), { opacity: 0, y: 18, scale: 0.96, transformOrigin: "50% 50%" });
      gsap.set(q(".asm-pipe"), { strokeDashoffset: 1 });
      gsap.set(q(".asm-carried"), { strokeDashoffset: 1 });
      gsap.set(q(".asm-lamp"), { opacity: 0, scale: 0.4, transformOrigin: "50% 50%" });
      gsap.set(q(".asm-label-true, .asm-label-false, .asm-badge, .asm-out"), { opacity: 0 });
      gsap.set([caption(1), caption(2), caption(3)], { opacity: 0, y: 18 });

      const tl = gsap.timeline({
        defaults: { ease: "power3.out", duration: 0.8 },
        scrollTrigger: {
          trigger: el,
          start: "top top",
          end: "+=340%",
          pin: true,
          scrub: 0.8,
          anticipatePin: 1,
          onToggle: (self) => document.documentElement.classList.toggle("is-held", self.isActive),
          onUpdate: (self) => {
            const p = self.progress;
            setStep(p < 0.22 ? 0 : p < 0.46 ? 1 : p < 0.76 ? 2 : 3);
          },
        },
      });

      const swap = (from: number, to: number, at: number) => {
        tl.to(caption(from), { opacity: 0, y: -18, duration: 0.45, ease: "power2.in" }, at);
        tl.to(caption(to), { opacity: 1, y: 0, duration: 0.6 }, at + 0.35);
      };

      // 1. The trigger.
      tl.fromTo(q(".asm-sheet"), { opacity: 0.35, scale: 1.04 }, { opacity: 1, scale: 1, duration: 1.2 }, 0);
      tl.fromTo(node("cron"), { scale: 1 }, { scale: 1.06, duration: 0.35, yoyo: true, repeat: 1, ease: "power2.inOut", transformOrigin: "50% 50%" }, 0.6);

      // 2. The steps, each with its pipe.
      swap(0, 1, 2.0);
      tl.to(pipe("http"), { strokeDashoffset: 0, duration: 0.5, ease: "power1.inOut" }, 2.5);
      tl.to(node("http"), { opacity: 1, y: 0, scale: 1 }, 2.7);
      tl.to(pipe("if"), { strokeDashoffset: 0, duration: 0.5, ease: "power1.inOut" }, 3.1);
      tl.to(node("if"), { opacity: 1, y: 0, scale: 1 }, 3.3);
      tl.to(pipe("email"), { strokeDashoffset: 0, duration: 0.6, ease: "power1.inOut" }, 3.7);
      tl.to(pipe("csv"), { strokeDashoffset: 0, duration: 0.6, ease: "power1.inOut" }, 3.8);
      tl.to(node("email"), { opacity: 1, y: 0, scale: 1 }, 3.95);
      tl.to(node("csv"), { opacity: 1, y: 0, scale: 1 }, 4.1);
      tl.to(q(".asm-label-true, .asm-label-false"), { opacity: 1, duration: 0.4 }, 4.3);

      // 3. The run: the item travels, the pipe behind it turns teal, lamps light as it leaves each node.
      swap(1, 2, 4.6);
      const start = 5.1;
      const travel = 2.4;
      tl.to(q(".asm-item"), { opacity: 1, duration: 0.2 }, start - 0.1);
      tl.to(q(".asm-item"), { duration: travel, ease: "none", motionPath: { path: `#asm-route-${v.name}`, align: `#asm-route-${v.name}`, alignOrigin: [0.5, 0.5] } }, start);
      tl.to(q(".asm-carried"), { strokeDashoffset: 0, duration: travel, ease: "none" }, start);
      tl.to(lamp("cron"), { opacity: 1, scale: 1, duration: 0.3 }, start);
      for (const [id, at] of [["http", v.exits.http], ["if", v.exits.if], ["email", 1]] as const) {
        const t = start + travel * at;
        tl.fromTo(ring(id), { opacity: 0 }, { opacity: 1, duration: 0.25, yoyo: true, repeat: 1 }, t - 0.45);
        tl.to(lamp(id), { opacity: 1, scale: 1, duration: 0.3 }, t);
      }
      // The false branch was not taken: it steps back rather than pretending.
      tl.to([node("csv"), pipe("csv"), q(".asm-label-false")], { opacity: 0.4, duration: 0.5 }, start + travel * v.exits.if);
      tl.to(q(".asm-item"), { opacity: 0, duration: 0.3 }, start + travel + 0.05);
      tl.fromTo(q(".asm-out"), { opacity: 0, y: 16 }, { opacity: 1, y: 0 }, start + travel + 0.1);

      // 4. It repeats; the drawing settles as the playground takes over.
      swap(2, 3, 8.3);
      tl.fromTo(q(".asm-badge"), { opacity: 0, y: 8, scale: 0.94 }, { opacity: 1, y: 0, scale: 1, transformOrigin: "0% 50%" }, 8.6);
      tl.to(scope, { scale: 0.92, y: 24, opacity: 0.55, duration: 1.1, ease: "power2.inOut" }, 9.6);
      tl.to({}, { duration: 0.3 }, 10.7);
    };

    mm.add("(min-width: 768px)", () => build("wide"));
    mm.add("(max-width: 767px)", () => build("narrow"));
    return () => {
      mm.revert();
      document.documentElement.classList.remove("is-held");
      setStep(3);
    };
  }, []);

  return (
    <section ref={root} aria-label="How a flow comes together" className="asm relative overflow-hidden border-y border-line">
      <div className="asm-sheet drafting absolute inset-0" aria-hidden />
      <div className="relative mx-auto grid min-h-[100svh] max-w-6xl content-center items-center gap-6 px-4 py-10 md:grid-cols-[minmax(0,0.78fr)_minmax(0,1.5fr)] md:gap-10 md:px-8">
        <div>
          <ol aria-label="Steps" className="mb-5 flex gap-1.5">
            {captions.map((c, i) => (
              <li
                key={c.title}
                aria-current={i === step ? "step" : undefined}
                className={clsx(
                  "h-1.5 w-9 rounded-full transition-colors duration-300",
                  i < step ? "bg-pipe" : i === step ? "bg-water" : "bg-line-strong",
                )}
              >
                <span className="sr-only">{c.title}</span>
              </li>
            ))}
          </ol>
          <div className="asm-captions relative">
            {captions.map((c) => (
              <div key={c.title} className="asm-caption">
                <h2 className="font-[family-name:var(--font-condensed)] text-[34px] font-semibold leading-[1.05] tracking-tight text-ink md:text-[42px]">
                  {c.title}
                </h2>
                <p className="mt-3 max-w-[36ch] text-[17px] leading-relaxed text-ink-soft">{c.text}</p>
              </div>
            ))}
          </div>
        </div>
        <div className="relative">
          <Flow v={wide} className="hidden md:block" />
          {/* Tall drawing on phones: its width follows the room left under the captions (aspect 360:620). */}
          <Flow v={narrow} className="mx-auto w-[min(320px,calc(52svh*0.58))] md:hidden" />
        </div>
      </div>
    </section>
  );
}
