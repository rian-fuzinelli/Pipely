"use client";

import { useEffect, useState } from "react";
import { registerGsap } from "@/lib/cinema";

/**
 * The page as a pipe (wide screens). Water fills the pipe as the reader scrolls (--page-p from the motion runtime),
 * and each section is a fitting whose lamp lights once it is reached. The fittings are also links to their sections.
 * Each fitting sits where its section starts in the scroll, so the lamp lights as the section takes over the screen.
 */
export function FlowLine({ sections }: { sections: { id: string; label: string }[] }) {
  const [stops, setStops] = useState<Record<string, number>>({});

  useEffect(() => {
    const measure = () => {
      const max = document.documentElement.scrollHeight - window.innerHeight;
      const next: Record<string, number> = {};
      for (const { id } of sections) {
        const el = document.getElementById(id);
        // Measure from the document, through any pin spacer, so held acts do not skew the fittings.
        const box = (el?.closest(".pin-spacer") as HTMLElement | null) ?? el;
        const top = box ? box.getBoundingClientRect().top + window.scrollY : 0;
        if (el && max > 0) next[id] = Math.min(1, Math.max(0, (top - window.innerHeight * 0.4) / max));
      }
      setStops(next);
    };
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(document.body);
    // Pinned acts add scroll room when ScrollTrigger refreshes; the fittings must follow.
    const { ScrollTrigger } = registerGsap();
    ScrollTrigger.addEventListener("refresh", measure);
    return () => {
      observer.disconnect();
      ScrollTrigger.removeEventListener("refresh", measure);
    };
  }, [sections]);

  return (
    <nav
      aria-label="Page progress"
      className="flowline-nav fixed bottom-10 top-24 z-30 hidden w-6 xl:block"
      style={{ left: "max(12px, calc(50vw - 36rem - 44px))" }}
    >
      <span aria-hidden className="absolute inset-y-0 left-1/2 w-[5px] -translate-x-1/2 rounded-full bg-line" />
      <span aria-hidden className="flowline-fill absolute inset-y-0 left-1/2 w-[5px] -translate-x-1/2 rounded-full bg-water" />
      {sections.map(({ id, label }) => (
        <a
          key={id}
          href={`#${id}`}
          data-section-link
          aria-label={label}
          className="flowline-stop group absolute left-1/2 flex -translate-x-1/2 -translate-y-1/2 items-center"
          style={{ top: `${(stops[id] ?? 0) * 100}%`, ["--f" as string]: stops[id] ?? 0 }}
        >
          <span className="relative flex h-4 w-4 items-center justify-center rounded-full border-[1.5px] border-ink bg-paper transition-transform duration-150 group-hover:scale-110 group-aria-[current]:ring-4 group-aria-[current]:ring-water/25">
            <span aria-hidden className="flowline-lamp h-2 w-2 rounded-full bg-moss" />
          </span>
          <span className="flowline-label pointer-events-none absolute whitespace-nowrap rounded-md border border-line bg-paper px-2 py-0.5 text-xs font-medium text-ink shadow-sm">
            {label}
          </span>
        </a>
      ))}
    </nav>
  );
}

/** Narrow screens: the same pipe, lying under the header. */
export function FlowBar() {
  return (
    <span aria-hidden className="absolute inset-x-0 bottom-0 h-[3px] bg-line/60 xl:hidden">
      <span className="flowbar-fill absolute inset-0 bg-water" />
    </span>
  );
}
