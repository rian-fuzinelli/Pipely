"use client";

import { useEffect, useRef } from "react";
import { prefersReducedMotion, registerGsap } from "@/lib/cinema";

interface Case {
  title: string;
  text: string;
  screen: string;
  lines: [string, string][];
}

/** The three reference flows the end-to-end suite builds through the UI and runs on every change. */
const cases: Case[] = [
  {
    title: "File what lands in a folder",
    text: "New files in an inbox get a date prefix, move to the archive, and a message tells the team.",
    screen: "FR1 inbox to Discord",
    lines: [
      ["folder1", "report.txt created"],
      ["file1", "→ done/2026-11-24_report.txt"],
      ["discord1", "Filed 2026-11-24_report.txt"],
    ],
  },
  {
    title: "Watch a service every 15 minutes",
    text: "A schedule checks a status page. Failures send an email; healthy checks append a row to a CSV.",
    screen: "FR2 health check",
    lines: [
      ["cron1", "*/15 * * * *"],
      ["http1", "503 Service Unavailable"],
      ["if1", "true → email1"],
      ["email1", "sent to ops@example.test"],
    ],
  },
  {
    title: "Turn a webhook into an order",
    text: "An incoming POST is reshaped, a Python script computes the total, and the result goes to another system.",
    screen: "FR3 order intake",
    lines: [
      ["webhook1", "POST /hooks/…/orders"],
      ["set1", "customer, qty, price"],
      ["script1", "total = 7.5"],
      ["webhook2", "200 OK"],
    ],
  },
];

/**
 * The use-case rail. With motion, the section holds the screen while the rail travels sideways (breadth, not
 * argument), and each mini screen plays its run back as it enters. Without motion it is an ordinary grid.
 */
export function Cases() {
  const root = useRef<HTMLElement>(null);
  const rail = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const section = root.current;
    const track = rail.current;
    if (!section || !track || prefersReducedMotion()) return;
    const { gsap } = registerGsap();
    section.classList.add("is-panning");
    const ctx = gsap.context(() => {
      // Travel exactly the overflow, measured at each refresh so it is right at every width.
      const distance = () => Math.max(0, track.scrollWidth - track.clientWidth);
      gsap.to(track.children, {
        x: () => -distance(),
        ease: "none",
        scrollTrigger: {
          trigger: section,
          start: "top top",
          end: () => `+=${distance() * 1.1 + window.innerHeight * 0.2}`,
          pin: true,
          scrub: 0.8,
          invalidateOnRefresh: true,
          onToggle: (self) => document.documentElement.classList.toggle("is-held", self.isActive),
          anticipatePin: 1,
        },
      });
    }, section);
    return () => {
      ctx.revert();
      section.classList.remove("is-panning");
      document.documentElement.classList.remove("is-held");
    };
  }, []);

  return (
    <section ref={root} id="cases" className="cases relative scroll-mt-20 overflow-hidden py-20">
      <span aria-hidden data-reveal="draw" className="absolute inset-x-0 top-0 h-px bg-line-strong" />
      <div className="cases-frame mx-auto max-w-6xl px-4 md:px-8">
        <div className="cases-rail" ref={rail}>
          <header className="cases-item cases-intro" data-stagger="80">
            <h2 data-reveal="rise" className="font-[family-name:var(--font-condensed)] text-[34px] font-semibold leading-tight tracking-tight text-ink">
              Three flows it runs every day
            </h2>
            <p data-reveal="rise" className="mt-2 max-w-[44ch] text-[17px] text-ink-soft">
              These are the reference flows. The test suite builds each one through the UI and runs it end to end on every change.
            </p>
          </header>
          {cases.map((c) => (
            // Each mini screen plays its run back when it arrives: log lines in order, then the result.
            <article key={c.title} data-reveal="run" className="cases-item cases-card">
              <div className="mb-4 overflow-hidden rounded-[var(--radius-fitting)] border border-line bg-paper shadow-[0_20px_40px_-28px_rgba(29,42,47,0.5)]">
                <div className="flex items-center justify-between gap-2 border-b border-line bg-chalk/60 px-3 py-2 text-xs">
                  <span className="truncate font-medium text-ink">{c.screen}</span>
                  <span className="run-done inline-flex items-center gap-1.5 text-ink-soft" style={{ ["--d" as string]: `${c.lines.length * 230 + 120}ms` }}>
                    <span aria-hidden className="h-2 w-2 rounded-full bg-moss" />
                    Succeeded
                  </span>
                </div>
                <ul className="space-y-1.5 px-4 py-4 font-mono text-[13px]">
                  {c.lines.map(([node, out], i) => (
                    <li key={node} className="run-line flex gap-3" style={{ ["--d" as string]: `${i * 230}ms` }}>
                      <span className="w-20 shrink-0 text-pipe">{node}</span>
                      <span className="min-w-0 truncate text-ink">{out}</span>
                    </li>
                  ))}
                </ul>
              </div>
              <h3 className="text-xl font-semibold text-ink">{c.title}</h3>
              <p className="mt-1 text-[15px] leading-relaxed text-ink-soft">{c.text}</p>
            </article>
          ))}
          <p className="cases-item cases-note text-[15px] leading-relaxed text-ink-soft">
            All three run in CI on every pull request, on a fresh stack, with fake email and webhook services.
          </p>
        </div>
      </div>
    </section>
  );
}
