/** Pipely's mark: a pipe elbow feeding a fitting with a lit lamp. */
export function Logo({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 32 32" aria-hidden className={className}>
      <path d="M5 9h9a6 6 0 0 1 6 6v8" fill="none" stroke="var(--color-pipe)" strokeWidth="5" strokeLinecap="round" />
      <circle cx="20" cy="25" r="5" fill="var(--color-paper)" stroke="var(--color-ink)" strokeWidth="2" />
      <circle cx="20" cy="25" r="2" fill="var(--color-brass)" />
    </svg>
  );
}
