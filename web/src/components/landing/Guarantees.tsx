import { CountUp } from "./CountUp";

/**
 * Only what tests or measurements back. The latency bar uses a log scale from 1 ms to 10 s, so the measured p95
 * (tens of milliseconds) and the 2 s requirement both fit honestly on one axis.
 */
const MIN = Math.log10(1);
const MAX = Math.log10(10_000);
const at = (ms: number) => `${((Math.log10(ms) - MIN) / (MAX - MIN)) * 100}%`;

const ticks = [1, 10, 100, 1000, 10_000];
const tickLabel = (ms: number) => (ms >= 1000 ? `${ms / 1000} s` : `${ms} ms`);

const measured = [
  { label: "16-core desktop", ms: 19 },
  { label: "1 CPU, 512 MB per service", ms: 23 },
  { label: "CI runner", ms: 32 },
];

const limits: [string, string, string][] = [
  ["Expression run time", "1 s", "ExpressionEvaluatorTests"],
  ["Item size", "10 MB", "Nodes tests"],
  ["Captured script and HTTP output", "1 MB per node", "Nodes tests"],
  ["Node timeout", "5 min (configurable)", "FlowRunnerTests"],
  ["Run timeout", "30 min (configurable)", "FlowRunnerTests"],
  ["Retries per node", "0 to 5, exponential backoff", "FlowRunnerTests"],
  ["Runs in parallel per Worker", "4 (configurable)", "Worker setting"],
  ["Sign-in attempts per IP", "10 a minute, lockout after 5 failures", "HardeningTests"],
  ["Webhook calls per IP", "120 a minute (configurable)", "HardeningTests"],
  ["History kept", "30 days (Settings)", "RetentionTests"],
];

export function Guarantees() {
  return (
    <div className="grid gap-10 lg:grid-cols-[1.1fr_1fr]">
      <div className="min-w-0">
        <h3 className="text-lg font-semibold text-ink">A manual run starts in tens of milliseconds</h3>
        <p className="mt-1 max-w-[60ch] text-[15px] text-ink-soft">
          95th percentile from pressing Run to the Worker picking the run up, over 100 runs. The requirement is under 2 s.
          The benchmark runs in CI on every change.
        </p>

        <div className="mt-6" data-reveal="grow" role="img" aria-label="Measured p95: 19, 23 and 32 milliseconds, against a 2 second requirement, on a log scale">
          <div className="relative h-24">
            <div className="absolute inset-x-0 top-10 h-[6px] rounded-full bg-line" />
            <div className="grow-fill absolute top-10 h-[6px] rounded-l-full bg-pipe" style={{ left: 0, width: at(32) }} />
            <div className="absolute top-6 h-[30px] w-px bg-signal" style={{ left: at(2000) }} />
            <span className="absolute top-0 -translate-x-1/2 whitespace-nowrap text-xs font-medium text-signal" style={{ left: at(2000) }}>
              2 s requirement
            </span>
            {ticks.map((t) => (
              <span
                key={t}
                className={`absolute top-[3.6rem] whitespace-nowrap text-[11px] tabular-nums text-ink-faint ${t === ticks[ticks.length - 1] ? "-translate-x-full" : t === ticks[0] ? "" : "-translate-x-1/2"}`}
                style={{ left: at(t) }}
              >
                {tickLabel(t)}
              </span>
            ))}
          </div>
          <ul className="mt-2 space-y-1 text-sm">
            {measured.map((m) => (
              <li key={m.label} className="flex items-baseline justify-between gap-4 border-b border-line py-1.5">
                <span className="text-ink-soft">{m.label}</span>
                <span className="font-semibold tabular-nums text-ink">
                  <CountUp value={m.ms} suffix=" ms" />
                </span>
              </li>
            ))}
          </ul>
          <p className="mt-3 text-[13px] text-ink-faint">
            Not measured yet: throughput with many runs at once, very large item counts, and more than one Worker.
          </p>
        </div>
      </div>

      <div className="min-w-0">
        <h3 className="text-lg font-semibold text-ink">Limits you can rely on</h3>
        <p className="mt-1 text-[15px] text-ink-soft">Each one is enforced in code and covered by the named tests.</p>
        <div className="mt-4 overflow-x-auto rounded-[var(--radius-fitting)] border border-line bg-paper">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-line text-[13px] text-ink-faint">
              <tr>
                <th className="px-4 py-2 font-medium">Limit</th>
                <th className="px-4 py-2 font-medium">Value</th>
                <th className="hidden px-4 py-2 font-medium sm:table-cell">Checked by</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line" data-stagger="45">
              {limits.map(([what, value, test]) => (
                <tr key={what} data-reveal="rise">
                  <td className="px-4 py-2 text-ink">{what}</td>
                  <td className="px-4 py-2 font-medium text-ink">{value}</td>
                  <td className="hidden px-4 py-2 font-mono text-xs text-ink-faint sm:table-cell">{test}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
