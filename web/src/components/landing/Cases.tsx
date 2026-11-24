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

export function Cases() {
  return (
    <div className="grid gap-x-6 gap-y-10 md:grid-cols-3">
      {cases.map((c, caseIndex) => (
        // Each mini screen plays its run back when it arrives: log lines in order, then the result.
        <article key={c.title} data-reveal="run">
          <div className="mb-4 overflow-hidden rounded-[var(--radius-fitting)] border border-line bg-paper">
            <div className="flex items-center justify-between gap-2 border-b border-line bg-chalk/60 px-3 py-1.5 text-xs">
              <span className="truncate font-medium text-ink">{c.screen}</span>
              <span className="run-done inline-flex items-center gap-1.5 text-ink-soft" style={{ ["--d" as string]: `${caseIndex * 160 + c.lines.length * 230 + 120}ms` }}>
                <span aria-hidden className="h-2 w-2 rounded-full bg-moss" />
                Succeeded
              </span>
            </div>
            <ul className="space-y-1 px-3 py-3 font-mono text-xs">
              {c.lines.map(([node, out], i) => (
                <li key={node} className="run-line flex gap-3" style={{ ["--d" as string]: `${caseIndex * 160 + i * 230}ms` }}>
                  <span className="w-20 shrink-0 text-pipe">{node}</span>
                  <span className="min-w-0 truncate text-ink">{out}</span>
                </li>
              ))}
            </ul>
          </div>
          <h3 className="text-lg font-semibold text-ink">{c.title}</h3>
          <p className="mt-1 text-[15px] leading-relaxed text-ink-soft">{c.text}</p>
        </article>
      ))}
    </div>
  );
}
