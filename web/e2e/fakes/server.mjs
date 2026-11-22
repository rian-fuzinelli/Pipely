// Fake external services for the reference-flow E2E tests. No dependencies, so it runs on plain node.
//   POST /capture/:name     records the JSON (or text) body under :name (stands in for Discord and webhooks)
//   GET  /captured/:name    returns everything recorded under :name
//   GET  /health            answers with the status set by POST /control/status {"status":503}
import { createServer } from "node:http";

const captured = new Map();
let healthStatus = 200;

const json = (res, status, body) => {
  res.writeHead(status, { "Content-Type": "application/json" });
  res.end(JSON.stringify(body));
};

const readBody = (req) =>
  new Promise((resolve) => {
    let text = "";
    req.on("data", (c) => (text += c));
    req.on("end", () => {
      try {
        resolve(JSON.parse(text));
      } catch {
        resolve(text);
      }
    });
  });

createServer(async (req, res) => {
  const [, action, name] = new URL(req.url, "http://fakes").pathname.split("/");

  if (req.method === "POST" && action === "capture" && name) {
    captured.set(name, [...(captured.get(name) ?? []), await readBody(req)]);
    return json(res, 200, { ok: true });
  }
  if (req.method === "GET" && action === "captured" && name) return json(res, 200, captured.get(name) ?? []);
  if (req.method === "POST" && action === "control") {
    healthStatus = (await readBody(req)).status ?? 200;
    return json(res, 200, { status: healthStatus });
  }
  if (req.method === "GET" && action === "health") return json(res, healthStatus, { healthy: healthStatus === 200 });
  json(res, 404, { error: "not found" });
}).listen(4000, () => console.log("fakes listening on 4000"));
