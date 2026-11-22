"use client";

import { Handle, Position, type NodeProps } from "@xyflow/react";
import clsx from "clsx";
import { memo } from "react";
import { INPUT_PORT, type CanvasNode } from "./graph";

const ring: Record<string, string> = {
  Running: "border-sky-400 shadow-[0_0_0_3px_rgba(56,189,248,0.25)]",
  Succeeded: "border-emerald-400",
  Failed: "border-rose-500",
  Cancelled: "border-amber-400",
  Skipped: "border-zinc-600 opacity-60",
};

function PipelyNodeView({ data, selected }: NodeProps<CanvasNode>) {
  const { node, meta, status, errors } = data;
  const outputs = meta?.outputs.length ? meta.outputs : ["main"];
  const isTrigger = meta?.isTrigger ?? node.type.startsWith("trigger.");
  const hasErrors = !!errors?.length;

  return (
    <div
      data-testid={`node-${node.id}`}
      data-status={status ?? ""}
      className={clsx(
        "min-w-44 rounded-lg border-2 bg-zinc-900 px-3 py-2 text-left",
        hasErrors ? "border-rose-500" : status ? ring[status] : "border-zinc-700",
        selected && "outline outline-2 outline-offset-2 outline-violet-500",
      )}
    >
      {!isTrigger && <Handle type="target" position={Position.Left} id={INPUT_PORT} />}
      <div className="flex items-center gap-2">
        <span className={clsx("h-2 w-2 rounded-full", isTrigger ? "bg-amber-400" : "bg-violet-400")} />
        <span className="text-sm font-medium text-zinc-100">{node.name}</span>
      </div>
      <div className="mt-0.5 text-[11px] text-zinc-500">{meta?.name ?? `${node.type} (missing)`}</div>
      {hasErrors && <div className="mt-1 max-w-56 text-[11px] text-rose-400">{errors.join(" ")}</div>}
      {outputs.map((port, i) => (
        <Handle
          key={port}
          type="source"
          position={Position.Right}
          id={port}
          style={{ top: `${((i + 1) / (outputs.length + 1)) * 100}%` }}
        >
          {outputs.length > 1 && (
            <span className="pointer-events-none absolute left-3 -top-2 text-[10px] text-zinc-400">{port}</span>
          )}
        </Handle>
      ))}
    </div>
  );
}

export const PipelyNode = memo(PipelyNodeView);
