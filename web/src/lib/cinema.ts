"use client";

import gsap from "gsap";
import { MotionPathPlugin } from "gsap/MotionPathPlugin";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import Lenis from "lenis";

/**
 * The home page's cinematic layer: Lenis smooth scrolling driven by GSAP's ticker, and ScrollTrigger kept in step
 * with it. Pinned, scrubbed acts (the assembly, the use-case rail) register their own timelines with `gsap.context`.
 *
 * Everything here is skipped under prefers-reduced-motion: no smooth scrolling, no pinning, and every act renders its
 * finished state. src/lib/motion.ts (reveals, flowline, hero parallax) keeps working either way.
 */
let registered = false;

export function registerGsap() {
  if (!registered && typeof window !== "undefined") {
    gsap.registerPlugin(ScrollTrigger, MotionPathPlugin);
    registered = true;
  }
  return { gsap, ScrollTrigger };
}

export const prefersReducedMotion = () =>
  typeof window !== "undefined" && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

/** Starts smooth scrolling for the page. Returns a cleanup that restores native scrolling. */
export function startCinema(): () => void {
  registerGsap();
  if (prefersReducedMotion()) return () => {};

  const lenis = new Lenis({
    // A short, firm glide: smooth enough to feel built, short enough that the page never lags the hand.
    lerp: 0.12,
    wheelMultiplier: 1,
    // In-page links (section nav, flowline fittings, the skip link) glide to their targets below the sticky header.
    anchors: { offset: -64 },
  });

  lenis.on("scroll", ScrollTrigger.update);
  const tick = (time: number) => lenis.raf(time * 1000);
  gsap.ticker.add(tick);
  gsap.ticker.lagSmoothing(0);
  document.documentElement.classList.add("cinema");

  // Fonts change line heights after first layout; pinned acts must measure the final page.
  void document.fonts?.ready.then(() => ScrollTrigger.refresh());

  return () => {
    gsap.ticker.remove(tick);
    lenis.destroy();
    document.documentElement.classList.remove("cinema");
  };
}
