import clsx from "clsx";
import type {
  ButtonHTMLAttributes, InputHTMLAttributes, ReactNode, SelectHTMLAttributes, TextareaHTMLAttributes,
} from "react";

type Variant = "primary" | "ghost" | "danger" | "quiet";

const buttonBase =
  "inline-flex items-center justify-center gap-1.5 whitespace-nowrap rounded-[var(--radius-control)] px-3 h-8 text-sm font-medium transition-colors disabled:cursor-not-allowed disabled:opacity-45";

const buttonVariant: Record<Variant, string> = {
  primary: "bg-pipe text-white hover:bg-pipe-deep",
  ghost: "border border-line-strong bg-paper text-ink hover:border-ink-faint hover:bg-chalk",
  danger: "border border-signal/40 bg-paper text-signal hover:bg-signal-wash",
  quiet: "text-ink-soft hover:bg-line/50 hover:text-ink",
};

export function Button({ variant = "ghost", className, ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: Variant }) {
  return <button {...props} className={clsx(buttonBase, buttonVariant[variant], className)} />;
}

const field =
  "w-full rounded-[var(--radius-control)] border border-line-strong bg-paper px-2.5 py-1.5 text-sm text-ink placeholder:text-ink-faint outline-none transition-colors focus:border-pipe focus:ring-2 focus:ring-pipe/15 disabled:bg-chalk disabled:text-ink-soft";

export function Input({ className, ...props }: InputHTMLAttributes<HTMLInputElement>) {
  return <input {...props} className={clsx(field, className)} />;
}

export function Textarea({ className, ...props }: TextareaHTMLAttributes<HTMLTextAreaElement>) {
  return <textarea {...props} className={clsx(field, "font-mono text-[13px] leading-relaxed", className)} />;
}

export function Select({ className, ...props }: SelectHTMLAttributes<HTMLSelectElement>) {
  return <select {...props} className={clsx(field, "pr-8", className)} />;
}

export function Label({ children, hint }: { children: ReactNode; hint?: string }) {
  return (
    <span className="mb-1 block text-[13px] font-medium text-ink-soft">
      {children}
      {hint && <span className="ml-1.5 font-normal text-ink-faint">{hint}</span>}
    </span>
  );
}

const lamp: Record<string, string> = {
  Queued: "bg-ink-faint",
  Running: "bg-water animate-lamp",
  Succeeded: "bg-moss",
  Failed: "bg-signal",
  Cancelled: "bg-brass",
  Skipped: "bg-line-strong",
};

/** A status lamp plus its word: state is never carried by color alone. */
export function Badge({ status }: { status: string }) {
  return (
    <span className="inline-flex items-center gap-1.5 text-[13px] font-medium text-ink">
      <span aria-hidden className={clsx("h-2 w-2 rounded-full", lamp[status] ?? "bg-ink-faint")} />
      {status}
    </span>
  );
}

export function PageHeader({ title, description, children }: { title: string; description?: string; children?: ReactNode }) {
  return (
    <header className="mb-6 flex flex-wrap items-end justify-between gap-x-6 gap-y-3">
      <div className="min-w-0">
        <h1 className="font-[family-name:var(--font-condensed)] text-[28px] font-semibold leading-tight tracking-tight text-ink">{title}</h1>
        {description && <p className="mt-1 max-w-[62ch] text-sm text-ink-soft">{description}</p>}
      </div>
      {children && <div className="flex flex-wrap items-center gap-2">{children}</div>}
    </header>
  );
}

export function ErrorText({ children }: { children: ReactNode }) {
  return children ? (
    <p role="alert" className="mb-3 rounded-[var(--radius-control)] border border-signal/30 bg-signal-wash px-3 py-2 text-sm text-signal">
      {children}
    </p>
  ) : null;
}

/** Rows on paper with hairlines between them; the header row stays quiet. */
export function Table({ head, children }: { head: string[]; children: ReactNode }) {
  return (
    <div className="overflow-x-auto rounded-[var(--radius-fitting)] border border-line bg-paper">
      <table className="w-full text-left text-sm">
        <thead className="border-b border-line text-[13px] text-ink-faint">
          <tr>
            {head.map((h, i) => (
              <th key={`${h}-${i}`} className="px-4 py-2.5 font-medium">{h}</th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y divide-line">{children}</tbody>
      </table>
    </div>
  );
}

export const Td = ({ children, className }: { children?: ReactNode; className?: string }) => (
  <td className={clsx("px-4 py-3 align-middle text-ink", className)}>{children}</td>
);

/** An empty list is an invitation to act: say what goes here and offer the first step. */
export function EmptyState({ title, children, action }: { title: string; children?: ReactNode; action?: ReactNode }) {
  return (
    <div className="mt-4 flex flex-col items-start gap-3 rounded-[var(--radius-fitting)] border border-dashed border-line-strong bg-paper/60 px-6 py-8">
      <p className="font-medium text-ink">{title}</p>
      {children && <p className="max-w-[60ch] text-sm text-ink-soft">{children}</p>}
      {action}
    </div>
  );
}

export function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="mb-10">
      <h2 className="mb-3 text-[15px] font-semibold text-ink">{title}</h2>
      {children}
    </section>
  );
}
