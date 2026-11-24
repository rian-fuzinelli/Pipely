/// <reference lib="webworker" />
import type { JsonObject } from "@/lib/engine/expressions";
import { NodeError, runPlayground } from "@/lib/engine/nodes";

export type WorkerRequest = { items: JsonObject[]; set: JsonObject; if: JsonObject; executionId: string; now: string };
export type WorkerResponse =
  | { ok: true; result: ReturnType<typeof runPlayground> }
  | { ok: false; nodeId: "set" | "if" | null; message: string };

// Runs off the main thread, so the page can enforce the engine's 1 s expression limit by terminating the worker.
self.onmessage = (event: MessageEvent<WorkerRequest>) => {
  const { items, set, if: when, executionId, now } = event.data;
  try {
    const result = runPlayground(items, set, when, { executionId, now: new Date(now) });
    self.postMessage({ ok: true, result } satisfies WorkerResponse);
  } catch (e) {
    const nodeId = e instanceof NodeError ? (e.nodeId as "set" | "if") : null;
    self.postMessage({ ok: false, nodeId, message: e instanceof Error ? e.message : String(e) } satisfies WorkerResponse);
  }
};
