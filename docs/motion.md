# Motion in Pipely

Motion in Pipely has one job: show things moving through pipes. Items flow, lamps light, and the page itself fills
like a pipe as you read it. Anything that moves without serving that idea, or without answering something the user
did, is left out.

## Language

| Token | Value | Use |
|---|---|---|
| `--ease-glide` | `cubic-bezier(0.23, 1, 0.32, 1)` | Everything that arrives. Fast start, long settle. Never `ease-in` on UI. |
| Entrance | 14px rise, 620ms | Default reveal. A rise past ~24px reads as a slide. |
| Stagger | 30 to 110ms per item | Groups enter in reading order. Longer feels slow. |
| UI feedback | 120 to 280ms | Hover 150ms, press 140ms (`scale(0.97)`), panels and toasts ~240ms, page entrance 280ms. |
| Properties | `transform`, `opacity`, `clip-path` | Nothing else animates. Never `transition: all`. |

Each accent keeps its one meaning in motion too: **water blue** is something running now, **moss** is done, **teal**
is a pipe that carried items, **brass** is a trigger.

## Where it lives

- `web/src/lib/motion.ts`: the home page runtime. Markup declares motion with `data-*` attributes; the runtime only
  observes (IntersectionObserver, one rAF per scroll frame, reads before writes) and writes CSS custom properties. It
  builds no DOM and causes no React re-renders. See the header comment for every attribute.
- `web/src/app/globals.css`: the look of each reveal kind, the hero planes, the flowline, press feedback and the app's
  row and page entrances.
- Home page components in `web/src/components/landing/`: `HeroScene` (layered schematic), `FlowLine` (the page as a
  pipe), `CountUp` (measured numbers only).

## The cinematic layer (home page)

`web/src/lib/cinema.ts` adds **Lenis** smooth scrolling (driven by GSAP's ticker, synced with ScrollTrigger) and
registers **GSAP ScrollTrigger** and **MotionPathPlugin** (GSAP 3.15.1, Lenis 1.3.27, pinned). Two acts hold the
screen with scrubbed timelines:

- **Assembly** (`Assembly.tsx`, the peak, ~3.4 viewports): a pencil sketch of a flow is filled in step by step, the
  flow runs (item on a motion path, lamps in order, the untaken branch steps back), then the drawing settles as the
  playground arrives. Captions crossfade on the left; a four-step indicator shows where you are. Desktop and phone
  have their own layout of the same flow, built by `gsap.matchMedia`.
- **Use-case rail** (`Cases.tsx`): the section holds while the rail travels exactly its overflow sideways; each mini
  screen plays its run as it enters (IntersectionObserver sees the horizontal entry, no extra code).

While either act holds the screen, `<html>` gets `is-held` and the side flowline steps aside.

Every GSAP setup lives in `gsap.context` / `gsap.matchMedia` and is reverted on unmount. Under reduced motion there
is no Lenis, no pinning and no timeline: the acts render their finished state as ordinary sections.

## Rules that have already bitten

- **Transitions belong to the `[data-in]` state only.** If the base element carries the transition, the jump to the
  hidden state animates too and the entrance never plays.
- **Hide before paint.** The home page sets `motion-ready` in an inline script while the HTML is parsed, so the first
  frame is the hidden state rather than a flash of the finished page. A 4 s fallback removes it if the runtime never
  starts, so content never depends on JavaScript to be seen.
- **Never put `data-reveal` on elements React may replace** (keyed lists that change, tab content). They would mount
  without `data-in` and stay hidden. Reveal a stable wrapper instead.
- **Keep planes that must touch on one layer.** Pipes and nodes share one SVG so they stay joined at every width; only
  whole planes move at different rates.
- **`getPointAtLength` ignores `pathLength`.** Use a separate path without it as the route for anything travelling.
- **A held act never opens on an empty stage.** The assembly arrives with its trigger in place and a dashed sketch of
  what is coming; the rest fills in.
- **Fixed chrome steps aside during held scenes.** A horizontal rail passing under a fixed side element looks broken.
- **Measure through pin spacers.** Positions of sections after (or inside) a pin come from the spacer's box, and must
  be re-measured on `ScrollTrigger`'s `refresh` event.
- **Labels on branching pipes sit at the pipe ends,** clear of the curves.
- **Resolve the ending.** At the very bottom of the page, anything still on screen is treated as complete, so the
  last pipe is full and the last lamp is lit.

## Reduced motion

`prefers-reduced-motion: reduce` means fewer and gentler, never broken: every reveal shows at once, progress parks
at 1 (the hero shows its finished state with every lamp lit), pointer depth is off, and smooth scrolling is off. Check
it with Playwright's `reducedMotion: "reduce"` context.

## Verifying a change

Motion bugs live between screenshots. Before shipping motion work:

1. Capture the page at several scroll positions (desktop ~1440x900 and a 375px phone), and look at them.
2. Measure in the DOM what a screenshot cannot prove: planes moving at different rates (compare `getBoundingClientRect`
   tops between two scroll positions), lamp opacities, and `scrollWidth === innerWidth` on the phone.
3. Sample a load: poll the computed `transform` of the first headline line for the first second to confirm the
   entrance actually runs.
4. Run the reduced-motion pass and the full Playwright suite.
