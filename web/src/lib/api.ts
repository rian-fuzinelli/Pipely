/** RFC 7807 problem from the API. `errors` holds per-field (or per-node) validation messages. */
export class ApiError extends Error {
  constructor(public status: number, message: string, public errors: Record<string, string[]> = {}) {
    super(message);
  }
}

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const res = await fetch(`/api/v1${path}`, {
    method,
    credentials: "same-origin",
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  if (!res.ok) {
    let problem: { title?: string; detail?: string; errors?: Record<string, string[]> } = {};
    try {
      problem = await res.json();
    } catch {
      // empty body
    }
    throw new ApiError(res.status, problem.detail ?? problem.title ?? res.statusText, problem.errors ?? {});
  }

  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export const api = {
  get: <T>(path: string) => request<T>("GET", path),
  post: <T>(path: string, body?: unknown) => request<T>("POST", path, body ?? {}),
  put: <T>(path: string, body: unknown) => request<T>("PUT", path, body),
  del: <T = void>(path: string) => request<T>("DELETE", path),
};

export function errorText(error: unknown): string {
  if (error instanceof ApiError) {
    const fields = Object.values(error.errors).flat();
    return fields.length ? fields.join(" ") : error.message;
  }
  return error instanceof Error ? error.message : String(error);
}
