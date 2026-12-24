"use client";

import { useState } from "react";
import { CodeBlock, Tabs } from "./parts";

type Way = "docker" | "source";

const steps: Record<Way, { text: string; code: string; file: string }[]> = {
  docker: [
    { text: "Get the code and create your settings file.", file: "terminal", code: "git clone https://github.com/rian-fuzinelli/pipely.git && cd pipely\ncp .env.example .env" },
    { text: "Set a RabbitMQ password in .env. Compose refuses to start without one.", file: ".env", code: "RABBITMQ_PASSWORD=<a long random value>" },
    { text: "Start the UI, the API, the Worker and RabbitMQ.", file: "terminal", code: "docker compose up -d --build" },
    { text: "Open http://localhost:3000 and create the Admin account. For HTTPS, add the proxy profile (see the README).", file: "terminal", code: "docker compose ps   # every service shows healthy" },
  ],
  source: [
    { text: "Start RabbitMQ (or point to your own).", file: "terminal", code: "docker compose up -d rabbitmq" },
    { text: "Run the API and the Worker with the .NET SDK pinned in global.json.", file: "terminal", code: "dotnet run --project src/Pipely.Api\ndotnet run --project src/Pipely.Worker" },
    { text: "Run the UI; it proxies /api, /hubs and /hooks to the API on port 5160.", file: "terminal", code: "cd web && npm install && npm run dev" },
  ],
};

export function Start() {
  const [way, setWay] = useState<Way>("docker");

  return (
    <div className="max-w-3xl">
      <Tabs
        label="How to run Pipely"
        tabs={[
          { id: "docker", label: "Docker Compose" },
          { id: "source", label: "From source" },
        ]}
        value={way}
        onChange={setWay}
        className="mb-6 w-fit rounded-lg border border-line bg-chalk p-1"
      />
      {/* A pipe joins the steps and fills as the reader works down them (--p, "center" mode); each number lights
          once the water reaches it. The steps change with the tab, so nothing here is a one-time reveal. */}
      <ol className="relative space-y-6" data-progress="center">
        <span aria-hidden className="absolute bottom-3 left-[13px] top-3 w-[3px] rounded-full bg-line" />
        <span aria-hidden className="steps-fill absolute bottom-3 left-[13px] top-3 w-[3px] rounded-full bg-pipe" />
        {steps[way].map((step, i, all) => (
          <li key={i} className="relative grid grid-cols-[2rem_1fr] gap-3">
            <span aria-hidden className="relative flex h-7 w-7 items-center justify-center rounded-full border-[1.5px] border-ink bg-paper text-sm font-semibold tabular-nums text-ink">
              {i + 1}
              <span
                className="step-lamp absolute -inset-[1.5px] flex items-center justify-center rounded-full bg-pipe text-white"
                style={{ ["--at" as string]: i / all.length }}
              >
                {i + 1}
              </span>
            </span>
            <div className="min-w-0 space-y-2">
              <p className="pt-0.5 text-[15px] text-ink">{step.text}</p>
              <CodeBlock code={step.code} language="shell" title={step.file} />
            </div>
          </li>
        ))}
      </ol>
      <p className="mt-8 text-[15px] text-ink-soft">
        Want to see the engine first?{" "}
        <a href="#playground" className="font-medium text-pipe underline decoration-pipe/40 underline-offset-4 transition-[text-decoration-color,color] duration-150 hover:text-pipe-deep hover:decoration-pipe-deep">
          Go back to the playground
        </a>
        .
      </p>
    </div>
  );
}
