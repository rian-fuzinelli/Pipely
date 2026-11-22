"use client";

import { HubConnectionBuilder, HttpTransportType, LogLevel, type HubConnection } from "@microsoft/signalr";
import { useEffect, useRef } from "react";
import type { ExecutionEvent } from "./types";

/** Next.js rewrites do not upgrade WebSockets, so the proxied hub uses SSE, with long polling as fallback. */
function connect(): HubConnection {
  return new HubConnectionBuilder()
    .withUrl("/hubs/executions", { transport: HttpTransportType.ServerSentEvents | HttpTransportType.LongPolling })
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();
}

/** Subscribes to one execution (`Watch`) or, with `"all"`, to execution-level changes (`WatchAll`). */
export function useExecutionEvents(target: string | null, onEvent: (e: ExecutionEvent) => void) {
  const handler = useRef(onEvent);
  useEffect(() => {
    handler.current = onEvent;
  });

  useEffect(() => {
    if (!target) return;
    const connection = connect();
    const subscribe = () => (target === "all" ? connection.invoke("WatchAll") : connection.invoke("Watch", target));
    connection.on("event", (e: ExecutionEvent) => handler.current(e));
    connection.onreconnected(() => void subscribe());
    let stopped = false;
    connection
      .start()
      .then(() => (stopped ? undefined : subscribe()))
      .catch(() => undefined);
    return () => {
      stopped = true;
      void connection.stop();
    };
  }, [target]);
}
