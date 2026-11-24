"use client";

import { useEffect, useState } from "react";

/**
 * The hero's layered schematic (desktop). Three planes at different depths, all moved by the hero's --p and the
 * pointer's --mx/--my (see globals.css, .scene-*):
 *   back   drafting paper, lags the page most
 *   mid    the flow itself: pipes and nodes, one SVG so they stay joined at any width
 *   front  the message the flow sends, travelling against the page so it slides across the schematic
 * Scrolling pushes the file along the pipe ([data-along]); each node's lamp lights once the file has passed it.
 * The run has its own progress (--run), anchored to the scene: from the first scroll on desktop, and from when the
 * scene enters the lower part of a phone screen, where it sits below the hero text.
 */
const PIPE = "M156 89 C185 89 180 229 207 229 L353 229 C382 229 377 369 404 369";

const nodes = [
  { x: 10, y: 60, title: "New file", kind: "Folder trigger", trigger: true, at: -1, run: -1 },
  { x: 207, y: 200, title: "Date and move", kind: "File", trigger: false, at: 0.4, run: 0.32 },
  { x: 404, y: 340, title: "Tell the team", kind: "Discord", trigger: false, at: 0.66, run: 0.6 },
];

export function HeroScene() {
  // A fixed date renders on the server; the visitor's own date replaces it after hydration.
  const [day, setDay] = useState("2026-11-24");
  useEffect(() => setDay(new Date().toISOString().slice(0, 10)), []);

  return (
    <div
      aria-hidden
      className="relative aspect-[560/460] w-full select-none"
      data-progress="anchor:0.15"
      data-progress-narrow="anchor:0.8"
      data-progress-var="--run"
    >
      <div
        className="scene-back drafting absolute -inset-[8%] rounded-[24px]"
        style={{ maskImage: "radial-gradient(closest-side, #000 62%, transparent)", WebkitMaskImage: "radial-gradient(closest-side, #000 62%, transparent)" }}
      />

      <svg viewBox="0 0 560 460" className="scene-mid absolute inset-0 h-full w-full overflow-visible">
        <g data-reveal="draw-path" fill="none" strokeLinecap="round">
          <path d={PIPE} pathLength={1} stroke="var(--color-line-strong)" strokeWidth="7" />
        </g>
        {/* The stretch of pipe the file has already carried water through. */}
        <path className="scene-carried" d={PIPE} pathLength={1} fill="none" stroke="var(--color-pipe)" strokeWidth="7" strokeLinecap="round" />
        {/* The route the file follows. No pathLength here: getPointAtLength must work in user units. */}
        <path id="hero-route" d={PIPE} fill="none" stroke="none" />

        {/* The file travelling the pipe; drawn before the nodes so it passes behind them. */}
        <g data-along="hero-route" data-along-span="0.7">
          <circle r="11" fill="var(--color-water)" opacity="0.18" />
          <circle r="6.5" fill="var(--color-water)" stroke="var(--color-paper)" strokeWidth="2" />
        </g>

        <g data-stagger="110">
          {nodes.map((n) => (
            <g key={n.title} data-reveal="rise">
              <g transform={`translate(${n.x} ${n.y})`}>
                <rect width="146" height="58" rx="10" fill="var(--color-paper)" stroke="var(--color-ink)" strokeWidth="1.5" />
                <rect width="6" height="58" rx="3" fill={n.trigger ? "var(--color-brass)" : "var(--color-pipe)"} />
                <text x="18" y="25" fontSize="13" fontWeight="600" fill="var(--color-ink)" fontFamily="var(--font-sans)">{n.title}</text>
                <text x="18" y="43" fontSize="11" fill="var(--color-ink-faint)" fontFamily="var(--font-sans)">{n.kind}</text>
                <circle cx="130" cy="16" r="5" fill="var(--color-line)" />
                <circle cx="130" cy="16" r="9" fill="none" stroke="var(--color-water)" strokeWidth="2" className="scene-lamp-run" style={{ ["--at" as string]: n.run }} />
                <circle cx="130" cy="16" r="5" fill="var(--color-moss)" className="scene-lamp-on" style={{ ["--at" as string]: n.at }} />
              </g>
            </g>
          ))}
        </g>
      </svg>

      <div data-reveal="rise" className="absolute bottom-[1%] left-[-3%] w-[52%]" style={{ ["--d" as string]: "300ms" }}>
        <div className="scene-front rounded-[var(--radius-fitting)] border border-line bg-paper px-4 py-3 shadow-[0_18px_30px_-18px_rgba(29,42,47,0.45)]">
          <p className="text-[11px] text-ink-faint">Discord, #ops</p>
          <p className="mt-0.5 text-sm text-ink">
            <span className="font-semibold">Pipely</span> Filed {day}_report.txt
          </p>
        </div>
      </div>
    </div>
  );
}
