"use client";

import { Handle, Position, type NodeProps } from "@xyflow/react";
import clsx from "clsx";
import { memo } from "react";
import { INPUT_PORT, type CanvasNode } from "./graph";
import { nodeIcon } from "./icons";

const frame: Record<string, string> = {
  Running: "border-water ring-4 ring-water/15",
  Succeeded: "border-moss/70",
  Failed: "border-signal ring-4 ring-signal/10",
  Cancelled: "border-brass",
  Skipped: "border-dashed border-line-strong opacity-60",
};

const lamp: Record<string, string> = {
  Running: "bg-water animate-lamp",
  Succeeded: "bg-moss",
  Failed: "bg-signal",
  Cancelled: "bg-brass",
  Skipped: "bg-line-strong",
};

/** A fitting on the schematic: brass stripe for triggers, teal for everything else, and a status lamp. */
function PipelyNodeView({ data, selected }: NodeProps<CanvasNode>) {
  const { node, meta, status, errors } = data;
  const outputs = meta?.outputs.length ? meta.outputs : ["main"];
  const isTrigger = meta?.isTrigger ?? node.type.startsWith("trigger.");
  const hasErrors = !!errors?.length;
  const Icon = nodeIcon(meta?.icon);

  return (
    <div
      data-testid={`node-${node.id}`}
      data-status={status ?? ""}
      className={clsx(
        "relative w-56 rounded-[var(--radius-fitting)] border-[1.5px] bg-paper text-left transition-[border-color,box-shadow] duration-300",
        hasErrors ? "border-signal ring-4 ring-signal/10" : status ? frame[status] : "border-ink/70",
        selected && !hasErrors && "ring-4 ring-pipe/20",
      )}
    >
      <span aria-hidden className={clsx("absolute inset-y-0 left-0 w-1.5 rounded-l-[9px]", isTrigger ? "bg-brass" : "bg-pipe")} />
      {!isTrigger && <Handle type="target" position={Position.Left} id={INPUT_PORT} />}

      <div className="flex items-start gap-2.5 py-2.5 pl-4 pr-3">
        <span
          aria-hidden
          className={clsx(
            "mt-0.5 flex h-7 w-7 shrink-0 items-center justify-center rounded-md",
            isTrigger ? "bg-brass-wash text-brass" : "bg-pipe-wash text-pipe-deep",
          )}
        >
          <Icon className="h-4 w-4" />
        </span>
        <div className="min-w-0 flex-1">
          <div className="truncate text-sm font-semibold text-ink">{node.name}</div>
          <div className={clsx("truncate text-xs", meta ? "text-ink-faint" : "text-signal")}>{meta?.name ?? `${node.type} (missing plugin)`}</div>
        </div>
        <span
          aria-label={status ? `Status: ${status}` : undefined}
          className={clsx("mt-1.5 h-2.5 w-2.5 shrink-0 rounded-full border border-paper", status ? lamp[status] : "bg-line")}
        />
      </div>

      {hasErrors && (
        <div className="rounded-b-[9px] border-t border-signal/20 bg-signal-wash px-4 py-1.5 text-[11px] leading-snug text-signal">{errors.join(" ")}</div>
      )}

      {outputs.map((port, i) => (
        <Handle key={port} type="source" position={Position.Right} id={port} style={{ top: `${((i + 1) / (outputs.length + 1)) * 100}%` }}>
          {outputs.length > 1 && (
            <span className="pointer-events-none absolute left-3.5 top-1/2 -translate-y-1/2 rounded bg-paper px-1 text-[10px] font-medium text-ink-soft">
              {port}
            </span>
          )}
        </Handle>
      ))}
    </div>
  );
}

export const PipelyNode = memo(PipelyNodeView);
