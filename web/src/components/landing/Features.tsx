"use client";

import clsx from "clsx";
import { useState } from "react";
import type { Language } from "./highlight";
import { CodeBlock } from "./parts";

interface Feature {
  id: string;
  name: string;
  summary: string;
  body: string;
  code: string;
  language: Language;
  file: string;
}

const features: Feature[] = [
  {
    id: "triggers",
    name: "Triggers",
    summary: "Manual, schedule, folder and webhook.",
    body: "Each flow starts from one trigger. Schedules use 5-field cron with a time zone and skip or queue a run if the last one is still going. Folder triggers wait 2 s after the last write, so one file means one run. Webhooks can require a token.",
    language: "shell",
    file: "start a flow from anywhere",
    code: `curl -X POST http://localhost:3000/hooks/<flow-id>/orders \\
  -H 'Content-Type: application/json' \\
  -H 'X-Pipely-Token: <token>' \\
  -d '{"customer": "Ada", "qty": 3}'`,
  },
  {
    id: "nodes",
    name: "Built-in nodes",
    summary: "HTTP, files, CSV, scripts, logic, notifications.",
    body: "HTTP Request, File (read, write, rename, move, delete), CSV, Script (Python, Bash, PowerShell), If, Set, Email, Discord, Slack and outgoing webhooks. A flow is a graph of these nodes, stored as plain JSON and published as immutable versions.",
    language: "json",
    file: "flow definition",
    code: `{
  "nodes": [
    { "id": "cron1", "type": "trigger.cron", "parameters": { "cron": "*/15 * * * *" } },
    { "id": "http1", "type": "action.http", "parameters": { "url": "https://status.example.com" } },
    { "id": "if1", "type": "logic.if", "parameters": { "condition": "{{ $json.status != 200 }}" } }
  ],
  "edges": [
    { "from": "cron1", "fromPort": "main", "to": "http1", "toPort": "main" },
    { "from": "http1", "fromPort": "main", "to": "if1", "toPort": "main" }
  ]
}`,
  },
  {
    id: "expressions",
    name: "Expressions",
    summary: "Read any earlier data with {{ }}.",
    body: "Every parameter accepts JavaScript between double braces. A field that is one expression keeps its type, so numbers stay numbers; text with expressions becomes a string. Expressions run sandboxed, in strict mode, with a 1 s limit.",
    language: "json",
    file: "set.parameters.json",
    code: `{
  "fields": [
    { "name": "file", "value": "{{ $now.slice(0, 10) }}_{{ $json.name }}" },
    { "name": "kb", "value": "{{ Math.round($json.size / 1000) }}" },
    { "name": "status", "value": "{{ $node['http1'].json.status }}" }
  ]
}`,
  },
  {
    id: "reliability",
    name: "Retries and resume",
    summary: "Backoff per node, timeouts, retry from the failure.",
    body: "Each node can retry up to 5 times with exponential backoff. Nodes time out after 5 minutes and runs after 30, unless you set otherwise. A failed run can be retried from the node that failed, reusing what the earlier nodes already produced.",
    language: "json",
    file: "node settings",
    code: `{
  "id": "http1",
  "type": "action.http",
  "retry": { "maxAttempts": 3, "backoffMs": 2000 },
  "timeoutMs": 30000
}`,
  },
  {
    id: "history",
    name: "History and logs",
    summary: "Every run, every node's input and output.",
    body: "Runs show live on the canvas while they happen. Afterwards, the history keeps each node's input, output and log lines, filterable by flow, status and date, for 30 days by default. Credential values are masked in logs.",
    language: "shell",
    file: "the same history, over the API",
    code: `curl -b cookies.txt \\
  'http://localhost:3000/api/v1/executions?status=Failed&pageSize=20'`,
  },
  {
    id: "plugins",
    name: "Plugins",
    summary: "New node types as .NET class libraries.",
    body: "Write a class that implements INodeExecutor from the Pipely.Sdk package, publish it, and drop the folder into plugins/. Each plugin loads in its own AssemblyLoadContext; a broken one is skipped and reported, never taking Pipely down.",
    language: "shell",
    file: "install a plugin",
    code: `dotnet publish -c Release -o out
cp -r out plugins/MyCompany.Pipely.Nodes
docker compose restart api worker`,
  },
];

/** Features as a manual index: list on the left, detail with real code on the right; an accordion on small screens. */
export function Features() {
  const [selected, setSelected] = useState(features[0].id);
  const current = features.find((f) => f.id === selected)!;

  return (
    <div className="grid gap-6 lg:grid-cols-[minmax(16rem,22rem)_1fr] lg:gap-10">
      <ul className="min-w-0 divide-y divide-line border-y border-line" data-stagger="55">
        {features.map((f) => (
          <li key={f.id} data-reveal="rise">
            <button
              type="button"
              aria-pressed={f.id === selected}
              onClick={() => setSelected(f.id)}
              className={clsx(
                "group relative w-full px-4 py-3 text-left transition-colors duration-200",
                f.id === selected ? "bg-paper" : "hover:bg-paper/60",
              )}
            >
              {/* The selection marker grows in place rather than appearing, so the change of item is felt. */}
              <span
                aria-hidden
                className={clsx(
                  "absolute inset-y-2 left-0 w-[3px] origin-center rounded-full bg-pipe transition-transform duration-300 ease-glide",
                  f.id === selected ? "scale-y-100" : "scale-y-0 group-hover:scale-y-50 group-hover:bg-line-strong",
                )}
              />
              <span className="block font-semibold text-ink">{f.name}</span>
              <span className="block text-sm text-ink-soft">{f.summary}</span>
            </button>
            {f.id === selected && (
              <div className="animate-detail space-y-3 px-4 pb-4 lg:hidden">
                <Detail feature={f} />
              </div>
            )}
          </li>
        ))}
      </ul>
      <article key={current.id} className="animate-detail hidden space-y-4 self-start lg:sticky lg:top-20 lg:block">
        <h3 className="font-[family-name:var(--font-condensed)] text-2xl font-semibold text-ink">{current.name}</h3>
        <Detail feature={current} />
      </article>
    </div>
  );
}

function Detail({ feature }: { feature: Feature }) {
  return (
    <>
      <p className="max-w-[62ch] text-[15px] leading-relaxed text-ink-soft">{feature.body}</p>
      <CodeBlock code={feature.code} language={feature.language} title={feature.file} />
    </>
  );
}
