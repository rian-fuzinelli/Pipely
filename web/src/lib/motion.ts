/**
 * Pipely's motion runtime for the home page. Markup declares the motion with data attributes; this file only
 * observes and writes CSS custom properties. It never builds DOM and never re-renders React.
 *
 *   data-reveal="<kind>"   Fades/wipes in once, when 12% inside the viewport. CSS owns the look, keyed on [data-in].
 *   data-stagger="<ms>"    Gives each child --d = index * ms, for CSS transition delays.
 *   data-progress="<mode>" Writes --p (0..1) every frame it changes:
 *                            view       from entering the bottom of the viewport to leaving the top (default)
 *                            exit       from its top at the top of the viewport to fully scrolled past (heroes)
 *                            anchor:<f> from its top crossing f of the viewport height to its bottom crossing it
 *                            center     anchor:0.55
 *   data-progress-narrow   A different mode below 1024px wide, where the layout stacks.
 *   data-progress-var      Write a different custom property instead of --p (e.g. --run).
 *   data-along="<path id>" An SVG element moved along an SVG path by its nearest [data-progress] ancestor's --p;
 *                          data-along-span="0.7" makes it arrive at the end when --p reaches 0.7.
 *   data-pointer           Writes --mx/--my (-1..1), eased toward the pointer. Fine pointers only.
 *   a[data-section-link]   Gets aria-current="location" while its #section is the one being read.
 *
 * Also writes --page-p (0..1) on <html>. Scroll work is batched in one rAF per frame: all reads, then all writes.
 * Under prefers-reduced-motion everything is revealed at once, progress parks at 1 and pointer motion is off.
 */
const clamp = (v: number) => (v < 0 ? 0 : v > 1 ? 1 : v);

export function startMotion(root: HTMLElement): () => void {
  const html = document.documentElement;
  const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const finePointer = window.matchMedia("(hover: hover) and (pointer: fine)").matches;
  const cleanups: (() => void)[] = [];

  for (const group of root.querySelectorAll<HTMLElement>("[data-stagger]")) {
    const step = Number(group.dataset.stagger) || 60;
    Array.from(group.children).forEach((child, i) => (child as HTMLElement).style.setProperty("--d", `${i * step}ms`));
  }

  // Reveals: hidden only once this class is on <html>, so content never depends on JavaScript to be seen.
  // The hidden state must be styled before anything is marked in, or there is nothing to transition from and the
  // page-load moment never plays: add the class, then force one style pass.
  html.classList.add("motion-ready");
  html.setAttribute("data-motion", "");
  void root.offsetHeight;
  const reveals = root.querySelectorAll<HTMLElement>("[data-reveal]");
  if (reduce || !("IntersectionObserver" in window)) {
    reveals.forEach((el) => el.setAttribute("data-in", ""));
  } else {
    const io = new IntersectionObserver(
      (entries) => {
        for (const entry of entries) {
          if (!entry.isIntersecting) continue;
          entry.target.setAttribute("data-in", "");
          io.unobserve(entry.target);
        }
      },
      { rootMargin: "0px 0px -12% 0px" },
    );
    reveals.forEach((el) => io.observe(el));
    cleanups.push(() => io.disconnect());
  }

  // Scroll progress, section tracking and path travel: one batched frame per scroll/resize.
  const progress = Array.from(root.querySelectorAll<HTMLElement>("[data-progress]"));
  const along = Array.from(root.querySelectorAll<SVGGraphicsElement & HTMLOrSVGElement>("[data-along]")).flatMap((el) => {
    const path = document.getElementById(el.dataset.along ?? "") as SVGPathElement | null;
    const owner = el.closest<HTMLElement>("[data-progress]");
    const span = Number(el.dataset.alongSpan) || 1;
    return path && owner ? [{ el, path, length: path.getTotalLength(), owner, span }] : [];
  });
  const sections = Array.from(root.querySelectorAll<HTMLElement>("section[id]"));
  const links = Array.from(document.querySelectorAll<HTMLAnchorElement>("a[data-section-link]"));
  const last = new Map<HTMLElement, string>();
  let active: string | null | undefined;
  let frame = 0;

  const tick = () => {
    frame = 0;
    const vh = window.innerHeight;
    // Reads.
    const rects = progress.map((el) => el.getBoundingClientRect());
    const max = html.scrollHeight - vh;
    const pageP = max > 0 ? clamp(window.scrollY / max) : 0;
    const atBottom = max > 0 && window.scrollY >= max - 2;
    let current: string | null = null;
    for (const section of sections) if (section.getBoundingClientRect().top <= vh * 0.4) current = section.id;
    if (atBottom && sections.length) current = sections[sections.length - 1].id;

    // Writes.
    const values = new Map<HTMLElement, number>();
    progress.forEach((el, i) => {
      const r = rects[i];
      const mode = (window.innerWidth < 1024 && el.dataset.progressNarrow) || el.dataset.progress || "view";
      const anchor = mode === "center" ? 0.55 : mode.startsWith("anchor:") ? Number(mode.slice(7)) : null;
      // At the very end of the page, anything still on screen is complete: the page resolves rather than stopping short.
      const p = reduce || (atBottom && r.top < vh)
        ? 1
        : clamp(mode === "exit" ? -r.top / r.height : anchor !== null ? (vh * anchor - r.top) / r.height : (vh - r.top) / (vh + r.height));
      values.set(el, p);
      const text = p.toFixed(4);
      if (last.get(el) !== text) {
        el.style.setProperty(el.dataset.progressVar || "--p", text);
        last.set(el, text);
      }
    });
    for (const a of along) {
      const point = a.path.getPointAtLength(clamp((values.get(a.owner) ?? 0) / a.span) * a.length);
      a.el.setAttribute("transform", `translate(${point.x.toFixed(1)} ${point.y.toFixed(1)})`);
    }
    html.style.setProperty("--page-p", pageP.toFixed(4));
    if (current !== active) {
      active = current;
      for (const link of links) {
        if (link.getAttribute("href") === `#${current}`) link.setAttribute("aria-current", "location");
        else link.removeAttribute("aria-current");
      }
    }
  };
  const schedule = () => {
    if (!frame) frame = requestAnimationFrame(tick);
  };
  window.addEventListener("scroll", schedule, { passive: true });
  window.addEventListener("resize", schedule);
  const resize = new ResizeObserver(schedule);
  resize.observe(root);
  schedule();
  cleanups.push(() => {
    window.removeEventListener("scroll", schedule);
    window.removeEventListener("resize", schedule);
    resize.disconnect();
    cancelAnimationFrame(frame);
  });

  // Pointer depth: eased toward the pointer, and the loop stops itself once it has settled.
  const pointerEls = Array.from(root.querySelectorAll<HTMLElement>("[data-pointer]"));
  if (finePointer && !reduce && pointerEls.length) {
    const target = { x: 0, y: 0 };
    const now = { x: 0, y: 0 };
    let pointerFrame = 0;
    const step = () => {
      now.x += (target.x - now.x) * 0.08;
      now.y += (target.y - now.y) * 0.08;
      for (const el of pointerEls) {
        el.style.setProperty("--mx", now.x.toFixed(3));
        el.style.setProperty("--my", now.y.toFixed(3));
      }
      pointerFrame = Math.abs(target.x - now.x) + Math.abs(target.y - now.y) > 0.002 ? requestAnimationFrame(step) : 0;
    };
    const move = (e: PointerEvent) => {
      target.x = (e.clientX / window.innerWidth) * 2 - 1;
      target.y = (e.clientY / window.innerHeight) * 2 - 1;
      if (!pointerFrame) pointerFrame = requestAnimationFrame(step);
    };
    window.addEventListener("pointermove", move, { passive: true });
    cleanups.push(() => {
      window.removeEventListener("pointermove", move);
      cancelAnimationFrame(pointerFrame);
    });
  }

  return () => {
    cleanups.forEach((fn) => fn());
    html.classList.remove("motion-ready");
    html.removeAttribute("data-motion");
    html.style.removeProperty("--page-p");
  };
}
