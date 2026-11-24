"use client";

import clsx from "clsx";
import { Search } from "lucide-react";
import { useMemo, useState } from "react";
import { Input } from "@/components/ui";
import type { NodeType } from "@/lib/types";
import { nodeIcon } from "./icons";

export const DRAG_MIME = "application/x-pipely-node";

// A flow starts with a trigger, so triggers come first; plugin categories follow alphabetically.
const categoryOrder = ["Triggers", "Actions", "Logic", "Notifications"];
const rank = (category: string) => {
  const i = categoryOrder.indexOf(category);
  return i === -1 ? categoryOrder.length : i;
};

/** Searchable list of node types. Drag one onto the canvas, or click it to place it after the last node. */
export function Palette({ catalog, onAdd }: { catalog: NodeType[]; onAdd: (type: NodeType) => void }) {
  const [query, setQuery] = useState("");

  const groups = useMemo(() => {
    const q = query.toLowerCase();
    const matches = catalog.filter(
      (t) => !q || t.name.toLowerCase().includes(q) || t.type.includes(q) || t.category.toLowerCase().includes(q) || t.description.toLowerCase().includes(q),
    );
    const map = new Map<string, NodeType[]>();
    for (const t of matches) map.set(t.category, [...(map.get(t.category) ?? []), t]);
    return [...map.entries()].sort(([a], [b]) => rank(a) - rank(b) || a.localeCompare(b));
  }, [catalog, query]);

  return (
    <aside className="flex w-64 shrink-0 flex-col border-r border-line bg-paper">
      <div className="relative p-3">
        <Search aria-hidden className="pointer-events-none absolute left-5.5 top-1/2 h-4 w-4 -translate-y-1/2 text-ink-faint" />
        <Input placeholder="Search nodes" value={query} onChange={(e) => setQuery(e.target.value)} aria-label="Search nodes" className="pl-8" />
      </div>
      <div className="flex-1 space-y-4 overflow-y-auto px-2 pb-4">
        {groups.map(([category, types]) => (
          <div key={category}>
            <h3 className="px-2 pb-1 text-xs font-semibold text-ink-faint">{category}</h3>
            {types.map((t) => {
              const Icon = nodeIcon(t.icon);
              return (
                <button
                  key={t.type}
                  draggable
                  onDragStart={(e) => {
                    e.dataTransfer.setData(DRAG_MIME, t.type);
                    e.dataTransfer.effectAllowed = "move";
                  }}
                  onClick={() => onAdd(t)}
                  title={t.description}
                  aria-label={t.name}
                  data-testid={`palette-${t.type}`}
                  className="group flex w-full cursor-grab items-center gap-2.5 rounded-md px-2 py-1.5 text-left hover:bg-chalk active:cursor-grabbing"
                >
                  <span
                    aria-hidden
                    className={clsx(
                      "flex h-7 w-7 shrink-0 items-center justify-center rounded-md border",
                      t.isTrigger ? "border-brass/30 bg-brass-wash text-brass" : "border-pipe/20 bg-pipe-wash text-pipe-deep",
                    )}
                  >
                    <Icon className="h-3.5 w-3.5" />
                  </span>
                  <span className="min-w-0">
                    <span className="block text-sm font-medium text-ink">{t.name}</span>
                    <span className="block truncate text-xs text-ink-faint">{t.description}</span>
                  </span>
                </button>
              );
            })}
          </div>
        ))}
        {groups.length === 0 && <p className="px-2 text-[13px] text-ink-soft">No node matches “{query}”.</p>}
      </div>
    </aside>
  );
}
