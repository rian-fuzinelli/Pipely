export const fmtDate = (iso: string | null | undefined) => (iso ? new Date(iso).toLocaleString() : "—");

export function fmtDuration(start: string | null, end: string | null) {
  if (!start) return "—";
  const ms = (end ? new Date(end) : new Date()).getTime() - new Date(start).getTime();
  return ms < 1000 ? `${ms} ms` : `${(ms / 1000).toFixed(1)} s`;
}

export const statusColor: Record<string, string> = {
  Queued: "bg-zinc-500/20 text-zinc-300",
  Running: "bg-sky-500/20 text-sky-300",
  Succeeded: "bg-emerald-500/20 text-emerald-300",
  Failed: "bg-rose-500/20 text-rose-300",
  Cancelled: "bg-amber-500/20 text-amber-300",
  Skipped: "bg-zinc-500/20 text-zinc-400",
};
