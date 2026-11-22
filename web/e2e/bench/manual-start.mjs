// Measures how long a manual run takes to start: the POST /run round trip plus the time the Worker
// takes to pick the execution up (StartedAt - QueuedAt). Requirement: p95 < 2 s.
//
//   PIPELY_BASE_URL=http://localhost:3000 PIPELY_E2E_PASSWORD=... node e2e/bench/manual-start.mjs [runs]
const base = process.env.PIPELY_BASE_URL ?? "http://localhost:3000";
const runs = Number(process.argv[2] ?? 100);
const credentials = { email: "admin@pipely.test", password: process.env.PIPELY_E2E_PASSWORD };

let cookie = "";
async function call(method, path, body) {
  const res = await fetch(`${base}/api/v1${path}`, {
    method,
    headers: { "Content-Type": "application/json", cookie },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const setCookie = res.headers.get("set-cookie");
  if (setCookie) cookie = setCookie.split(";")[0];
  if (!res.ok) throw new Error(`${method} ${path} -> ${res.status} ${await res.text()}`);
  const text = await res.text();
  return text ? JSON.parse(text) : undefined;
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const percentile = (sorted, p) => sorted[Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1)];

await call("POST", "/auth/login", credentials);
const flow = await call("POST", "/flows", { name: `Benchmark ${new Date().toISOString()}`, tags: ["benchmark"] });
await call("PUT", `/flows/${flow.id}`, {
  name: flow.name,
  tags: ["benchmark"],
  definition: {
    nodes: [
      { id: "manual1", type: "trigger.manual", name: "Manual", typeVersion: 1, position: { x: 0, y: 0 } },
      { id: "set1", type: "logic.set", name: "Set", typeVersion: 1, position: { x: 250, y: 0 }, parameters: { fields: [{ name: "ok", value: true }] } },
    ],
    edges: [{ from: "manual1", fromPort: "main", to: "set1", toPort: "main" }],
  },
});
await call("POST", `/flows/${flow.id}/publish`);

const samples = [];
for (let i = 0; i < runs; i++) {
  const t0 = performance.now();
  const queued = await call("POST", `/flows/${flow.id}/run`, { items: [] });
  const requestMs = performance.now() - t0;

  let execution;
  do {
    await sleep(50);
    execution = (await call("GET", `/executions/${queued.id}`)).execution;
  } while (!execution.startedAt || !execution.finishedAt);

  const pickupMs = new Date(execution.startedAt) - new Date(execution.queuedAt);
  samples.push(requestMs + pickupMs);
}

const sorted = [...samples].sort((a, b) => a - b);
const fmt = (ms) => `${ms.toFixed(0)} ms`;
console.log(`runs: ${runs}`);
console.log(`p50: ${fmt(percentile(sorted, 50))}  p95: ${fmt(percentile(sorted, 95))}  p99: ${fmt(percentile(sorted, 99))}  max: ${fmt(sorted.at(-1))}`);
console.log(percentile(sorted, 95) < 2000 ? "PASS: p95 < 2 s" : "FAIL: p95 >= 2 s");
await call("DELETE", `/flows/${flow.id}`);
process.exit(percentile(sorted, 95) < 2000 ? 0 : 1);
