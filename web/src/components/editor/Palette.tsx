"use client";

import { useMemo, useState } from "react";
import { Input } from "@/components/ui";
import type { NodeType } from "@/lib/types";

export const DRAG_MIME = "application/x-pipely-node";

/** Searchable list of node types. Drag one onto the canvas, or click it to drop it at the center. */
export function Palette({ catalog, onAdd }: { catalog: NodeType[]; onAdd: (type: NodeType) => void }) {
  const [query, setQuery] = useState("");

  const groups = useMemo(() => {
    const q = query.toLowerCase();
    const matches = catalog.filter(
      (t) => !q || t.name.toLowerCase().includes(q) || t.type.includes(q) || t.category.toLowerCase().includes(q),
    );
    const map = new Map<string, NodeType[]>();
    for (const t of matches) map.set(t.category, [...(map.get(t.category) ?? []), t]);
    return [...map.entries()].sort(([a], [b]) => a.localeCompare(b));
  }, [catalog, query]);

  return (
    <aside className="flex w-56 shrink-0 flex-col border-r border-zinc-800 bg-zinc-900/40">
      <div className="p-2">
        <Input placeholder="Search nodes" value={query} onChange={(e) => setQuery(e.target.value)} aria-label="Search nodes" />
      </div>
      <div className="flex-1 space-y-3 overflow-y-auto px-2 pb-4">
        {groups.map(([category, types]) => (
          <div key={category}>
            <p className="px-1 pb-1 text-[11px] font-semibold uppercase tracking-wide text-zinc-500">{category}</p>
            {types.map((t) => (
              <button
                key={t.type}
                draggable
                onDragStart={(e) => {
                  e.dataTransfer.setData(DRAG_MIME, t.type);
                  e.dataTransfer.effectAllowed = "move";
                }}
                onClick={() => onAdd(t)}
                title={t.description}
                data-testid={`palette-${t.type}`}
                className="block w-full cursor-grab rounded-md px-2 py-1.5 text-left text-sm text-zinc-300 hover:bg-zinc-800"
              >
                {t.name}
              </button>
            ))}
          </div>
        ))}
      </div>
    </aside>
  );
}
