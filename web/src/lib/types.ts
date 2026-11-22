export type Role = "Admin" | "Editor" | "Viewer";

export interface CurrentUser { id: string; email: string; role: Role }

export interface FlowSummary {
  id: string; name: string; tags: string[]; isActive: boolean; currentVersionId: string | null; updatedAt: string;
  /** Set by the Worker when the trigger cannot run, e.g. a watched folder is missing. */
  triggerError: string | null;
}

export interface NodePosition { x: number; y: number }
export interface RetryPolicy { maxAttempts: number; backoffMs: number }

export interface FlowNode {
  id: string; type: string; name: string; typeVersion: number; position: NodePosition;
  parameters?: Record<string, unknown>; credentialId?: string | null; retry?: RetryPolicy | null; timeoutMs?: number | null;
}

export interface FlowEdge { from: string; fromPort: string; to: string; toPort: string }
export interface FlowDefinition { nodes: FlowNode[]; edges: FlowEdge[] }

export interface FlowDetail extends FlowSummary { definition: FlowDefinition }
export interface FlowVersion { id: string; number: number; publishedAt: string; publishedBy: string }

export interface JsonSchema {
  type?: string | string[]; title?: string; description?: string; default?: unknown; enum?: unknown[];
  format?: string; required?: string[]; properties?: Record<string, JsonSchema>; minimum?: number; maximum?: number;
}

export interface NodeType {
  type: string; name: string; category: string; description: string; icon: string; version: number;
  isTrigger: boolean; outputs: string[]; parametersSchema: JsonSchema;
}

export type ExecutionStatus = "Queued" | "Running" | "Succeeded" | "Failed" | "Cancelled";

export interface ExecutionSummary {
  id: string; flowId: string; flowVersionId: string; trigger: string; status: ExecutionStatus;
  queuedAt: string; startedAt: string | null; finishedAt: string | null; error: string | null; parentExecutionId: string | null;
}

export interface NodeRun {
  id: string; nodeId: string; attempt: number; status: string; input: unknown; output: unknown;
  startedAt: string; finishedAt: string | null; error: string | null;
}

export interface ExecutionDetail { execution: ExecutionSummary; nodeRuns: NodeRun[] }
export interface LogEntry { id: number; nodeId: string | null; level: string; message: string; timestamp: string }
export interface Page<T> { items: T[]; total: number; pageNumber: number; pageSize: number }

export interface Schedule {
  flowId: string; flowName: string; cron: string; timeZone: string; overlap: string; isActive: boolean; nextRuns: string[]; error: string | null;
}

export interface Credential { id: string; name: string; type: string; fields: string[] }
export interface User { id: string; email: string; role: Role; createdAt: string }

export interface ExecutionEvent {
  executionId: string; flowId: string; kind: "Execution" | "Node" | "Log"; status: string; at: string; nodeId?: string; message?: string;
}
