"use client";

import "lenis/dist/lenis.css";
import Link from "next/link";
import { useEffect, useRef, type ReactNode } from "react";
import { Assembly } from "@/components/landing/Assembly";
import { Cases } from "@/components/landing/Cases";
import { Features } from "@/components/landing/Features";
import { FlowBar, FlowLine } from "@/components/landing/FlowLine";
import { Guarantees } from "@/components/landing/Guarantees";
import { HeroScene } from "@/components/landing/HeroScene";
import { Pieces } from "@/components/landing/Pieces";
import { Playground } from "@/components/landing/Playground";
import { Start } from "@/components/landing/Start";
import { Logo } from "@/components/Logo";
import { useMe } from "@/lib/auth";
import { prefersReducedMotion, registerGsap, startCinema } from "@/lib/cinema";
import { startMotion } from "@/lib/motion";
import { siteOnly } from "@/lib/site";

/**
 * Runs while the HTML is parsed, before the hero paints, so the entrance starts from its hidden state instead of
 * flashing the finished page first. If the motion runtime has not started within 4 s (script blocked or failed),
 * the class is removed again and the page simply shows.
 */
const PRE_MOTION = `try{if(!matchMedia("(prefers-reduced-motion: reduce)").matches){var d=document.documentElement;d.classList.add("motion-ready");setTimeout(function(){if(!d.hasAttribute("data-motion"))d.classList.remove("motion-ready")},4000)}}catch(e){}`;

const sections = [
  { id: "playground", label: "Playground" },
  { id: "features", label: "Features" },
  { id: "interface", label: "Interface" },
  { id: "cases", label: "Use cases" },
  { id: "limits", label: "Limits" },
  { id: "start", label: "Get started" },
];

function Section({ id, title, intro, children }: { id: string; title: string; intro: string; children: ReactNode }) {
  return (
    <section id={id} className="relative scroll-mt-20 py-20">
      {/* The section rule runs out from the left as the section arrives: one pipe handing over to the next. */}
      <span aria-hidden data-reveal="draw" className="absolute inset-x-0 top-0 h-px bg-line-strong" />
      <div className="mx-auto max-w-6xl px-4 md:px-8">
        <div data-stagger="80">
          <h2 data-reveal="rise" className="font-[family-name:var(--font-condensed)] text-[34px] font-semibold leading-tight tracking-tight text-ink">
            {title}
          </h2>
          <p data-reveal="rise" className="mb-10 mt-2 max-w-[60ch] text-[17px] text-ink-soft">{intro}</p>
        </div>
        {children}
      </div>
    </section>
  );
}

/** Pipely's home page: what it is, shown working, then how to run it. Signed-in visitors can jump to their flows. */
export default function Home() {
  const { data: me } = useMe();
  const appLink = me ? { href: "/flows", label: "Open your flows" } : { href: "/login", label: "Sign in" };
  const root = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const el = root.current;
    if (!el) return;
    const stopMotion = startMotion(el);
    const stopCinema = startCinema();

    // The hero dissolves as it scrolls away: the copy lifts and fades, the scene recedes, handing over to the
    // assembly act. Scrubbed, so it follows the hand both ways.
    let revertHero = () => {};
    if (!prefersReducedMotion()) {
      const { gsap } = registerGsap();
      const ctx = gsap.context(() => {
        const hero = el.querySelector<HTMLElement>("[data-hero]")!;
        const trigger = { trigger: hero, start: "top top", end: "bottom top", scrub: 0.6 };
        gsap.to(hero.querySelector("[data-hero-copy]"), { y: -60, opacity: 0.15, ease: "none", scrollTrigger: trigger });
        gsap.to(hero.querySelector("[data-hero-scene]"), { scale: 0.9, opacity: 0.2, ease: "none", transformOrigin: "50% 30%", scrollTrigger: trigger });
      }, el);
      revertHero = () => ctx.revert();
    }

    return () => {
      revertHero();
      stopCinema();
      stopMotion();
    };
  }, []);

  return (
    <div ref={root} className="min-h-screen overflow-x-clip">
      <script dangerouslySetInnerHTML={{ __html: PRE_MOTION }} />
      <a href="#playground" className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-4 focus:z-50 focus:rounded-md focus:bg-paper focus:px-3 focus:py-2">
        Skip to the playground
      </a>

      <header className="sticky top-0 z-40 border-b border-line bg-chalk/90 backdrop-blur">
        <div className="mx-auto flex h-14 max-w-6xl items-center gap-6 px-4 md:px-8">
          <Link href="/" className="flex items-center gap-2 font-[family-name:var(--font-condensed)] text-lg font-semibold text-ink">
            <Logo className="h-7 w-7" />
            Pipely
          </Link>
          <nav aria-label="Sections" className="hidden gap-1 text-sm text-ink-soft lg:flex">
            {sections.map((s) => (
              <a
                key={s.id}
                href={`#${s.id}`}
                data-section-link
                className="rounded-md px-2 py-1 transition-colors duration-150 hover:text-ink aria-[current]:bg-paper aria-[current]:text-ink aria-[current]:shadow-[0_0_0_1px_var(--color-line)]"
              >
                {s.label}
              </a>
            ))}
          </nav>
          {!siteOnly && (
            <Link
              href={appLink.href}
              className="press press-lift ml-auto inline-flex h-8 items-center rounded-md bg-pipe px-3 text-sm font-medium text-white hover:bg-pipe-deep"
            >
              {appLink.label}
            </Link>
          )}
        </div>
        <FlowBar />
      </header>

      <FlowLine sections={sections} />

      <main>
        {/* The hero publishes --p as it scrolls away and --mx/--my from the pointer; the scene's planes read both. */}
        <section data-progress="exit" data-pointer data-hero className="scene relative">
          <div className="mx-auto grid max-w-6xl items-center gap-x-10 px-4 pb-12 pt-16 md:px-8 md:pt-24 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,0.95fr)] lg:pb-16">
            <div data-hero-copy>
              <h1 data-reveal="line" className="max-w-[18ch] font-[family-name:var(--font-condensed)] text-[44px] leading-[1.02] tracking-tight text-ink md:text-[64px] lg:text-[50px] xl:text-[56px]">
                <span className="line-mask">
                  <span className="font-semibold">Every chore runs through a pipe.</span>
                </span>
                <span className="line-mask">
                  <span className="font-sans font-normal text-ink-soft" style={{ ["--d" as string]: "120ms" }}>
                    Draw it once, and Pipely keeps it flowing.
                  </span>
                </span>
              </h1>
              <p data-reveal="rise" className="mt-6 max-w-[60ch] text-lg leading-relaxed text-ink-soft" style={{ ["--d" as string]: "380ms" }}>
                Pipely is a self-hosted automation tool. Connect a trigger (a schedule, a folder, a webhook) to steps that call
                APIs, move files, write CSVs, run scripts and send notifications. Then watch every run, node by node.
              </p>
              <div data-reveal="rise" className="mt-8 flex flex-wrap items-center gap-3" style={{ ["--d" as string]: "480ms" }}>
                {!siteOnly && (
                  <Link
                    href={appLink.href}
                    className="press press-lift inline-flex h-11 items-center rounded-md bg-pipe px-5 text-[15px] font-medium text-white hover:bg-pipe-deep"
                  >
                    {me ? "Open your flows" : "Sign in to Pipely"}
                  </Link>
                )}
                <a
                  href="#playground"
                  className="press inline-flex h-11 items-center rounded-md border-[1.5px] border-ink bg-paper px-5 text-[15px] font-medium text-ink hover:bg-chalk"
                >
                  Try the engine below
                </a>
                <a
                  href="#start"
                  className="px-2 text-[15px] font-medium text-pipe underline decoration-pipe/40 underline-offset-4 transition-[text-decoration-color,color] duration-150 hover:text-pipe-deep hover:decoration-pipe-deep"
                >
                  Run it on your machine
                </a>
              </div>
            </div>
            <div data-hero-scene className="mx-auto mt-12 w-full max-w-[560px] lg:mt-0">
              <HeroScene />
            </div>
          </div>
        </section>

        <Assembly />

        <section id="playground" aria-label="Playground" className="scroll-mt-20 py-20">
          <div className="mx-auto max-w-6xl px-4 md:px-8">
            <div data-reveal="wipe">
              <Playground />
            </div>
            <p className="mt-3 text-[13px] text-ink-faint">
              Runs in your browser with the same rules as the Worker: {"{{ }}"} expressions, Set and If, and the 1 s expression limit.
            </p>
          </div>
        </section>

        <Section id="features" title="What a flow can do" intro="Triggers start it, nodes do the work, and every parameter can read what came before.">
          <Features />
        </Section>

        <Section id="interface" title="The interface, working" intro="These are the real pieces of the app. Click them.">
          <Pieces />
        </Section>

        <Cases />

        <Section id="limits" title="Numbers you can check" intro="Measured, not estimated, and each limit points to the test that enforces it.">
          <Guarantees />
        </Section>

        <Section id="start" title="Run it on your machine" intro="One Docker Compose command brings up the UI, the API, the Worker and RabbitMQ.">
          <Start />
        </Section>
      </main>

      <footer className="border-t border-line bg-paper">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center gap-x-6 gap-y-3 px-4 py-8 text-sm text-ink-soft md:px-8">
          <span className="flex items-center gap-2 font-medium text-ink">
            <Logo className="h-5 w-5" />
            Pipely
          </span>
          <span>Self-hosted automation flows.</span>
          <nav aria-label="Footer" className="flex flex-wrap gap-4">
            {sections.map((s) => (
              <a key={s.id} href={`#${s.id}`} className="transition-colors duration-150 hover:text-ink">{s.label}</a>
            ))}
          </nav>
          <span className="ml-auto text-ink-faint">.NET 10, Next.js, RabbitMQ, SQLite</span>
        </div>
      </footer>
    </div>
  );
}
