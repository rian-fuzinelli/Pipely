"use client";

import Link from "next/link";
import type { ReactNode } from "react";
import { Cases } from "@/components/landing/Cases";
import { Features } from "@/components/landing/Features";
import { Guarantees } from "@/components/landing/Guarantees";
import { Pieces } from "@/components/landing/Pieces";
import { Playground } from "@/components/landing/Playground";
import { Start } from "@/components/landing/Start";
import { Logo } from "@/components/Logo";
import { useMe } from "@/lib/auth";

const nav = [
  { href: "#playground", label: "Playground" },
  { href: "#features", label: "Features" },
  { href: "#interface", label: "Interface" },
  { href: "#cases", label: "Use cases" },
  { href: "#limits", label: "Limits" },
  { href: "#start", label: "Get started" },
];

function Section({ id, title, intro, children }: { id: string; title: string; intro: string; children: ReactNode }) {
  return (
    <section id={id} className="scroll-mt-20 border-t border-line py-20">
      <div className="mx-auto max-w-6xl px-4 md:px-8">
        <h2 className="font-[family-name:var(--font-condensed)] text-[34px] font-semibold leading-tight tracking-tight text-ink">{title}</h2>
        <p className="mb-10 mt-2 max-w-[60ch] text-[17px] text-ink-soft">{intro}</p>
        {children}
      </div>
    </section>
  );
}

/** Pipely's home page: what it is, shown working, then how to run it. Signed-in visitors can jump to their flows. */
export default function Home() {
  const { data: me } = useMe();
  const appLink = me ? { href: "/flows", label: "Open your flows" } : { href: "/login", label: "Sign in" };

  return (
    <div className="min-h-screen">
      <a href="#playground" className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-4 focus:z-50 focus:rounded-md focus:bg-paper focus:px-3 focus:py-2">
        Skip to the playground
      </a>

      <header className="sticky top-0 z-40 border-b border-line bg-chalk/90 backdrop-blur">
        <div className="mx-auto flex h-14 max-w-6xl items-center gap-6 px-4 md:px-8">
          <Link href="/" className="flex items-center gap-2 font-[family-name:var(--font-condensed)] text-lg font-semibold text-ink">
            <Logo className="h-7 w-7" />
            Pipely
          </Link>
          <nav aria-label="Sections" className="hidden gap-5 text-sm text-ink-soft lg:flex">
            {nav.map((n) => (
              <a key={n.href} href={n.href} className="hover:text-ink">{n.label}</a>
            ))}
          </nav>
          <Link href={appLink.href} className="ml-auto inline-flex h-8 items-center rounded-md bg-pipe px-3 text-sm font-medium text-white hover:bg-pipe-deep">
            {appLink.label}
          </Link>
        </div>
      </header>

      <main>
        <section className="mx-auto max-w-6xl px-4 pb-12 pt-16 md:px-8 md:pt-24">
          <h1 className="max-w-[18ch] font-[family-name:var(--font-condensed)] text-[44px] leading-[1.02] tracking-tight text-ink md:text-[68px]">
            <span className="block font-semibold">Every chore runs through a pipe.</span>
            <span className="block font-sans font-normal text-ink-soft">Draw it once, and Pipely keeps it flowing.</span>
          </h1>
          <p className="mt-6 max-w-[60ch] text-lg leading-relaxed text-ink-soft">
            Pipely is a self-hosted automation tool. Connect a trigger (a schedule, a folder, a webhook) to steps that call
            APIs, move files, write CSVs, run scripts and send notifications. Then watch every run, node by node.
          </p>
          <div className="mt-8 flex flex-wrap items-center gap-3">
            <Link href={appLink.href} className="inline-flex h-11 items-center rounded-md bg-pipe px-5 text-[15px] font-medium text-white hover:bg-pipe-deep">
              {me ? "Open your flows" : "Sign in to Pipely"}
            </Link>
            <a href="#playground" className="inline-flex h-11 items-center rounded-md border-[1.5px] border-ink bg-paper px-5 text-[15px] font-medium text-ink hover:bg-chalk">
              Try the engine below
            </a>
            <a href="#start" className="px-2 text-[15px] font-medium text-pipe underline underline-offset-4 hover:text-pipe-deep">
              Run it on your machine
            </a>
          </div>
        </section>

        <section id="playground" aria-label="Playground" className="scroll-mt-20 pb-20">
          <div className="mx-auto max-w-6xl px-4 md:px-8">
            <Playground />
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

        <Section id="cases" title="Three flows it runs every day" intro="These are the reference flows. The test suite builds each one through the UI and runs it end to end on every change.">
          <Cases />
        </Section>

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
            {nav.map((n) => (
              <a key={n.href} href={n.href} className="hover:text-ink">{n.label}</a>
            ))}
          </nav>
          <span className="ml-auto text-ink-faint">.NET 10, Next.js, RabbitMQ, SQLite</span>
        </div>
      </footer>
    </div>
  );
}
