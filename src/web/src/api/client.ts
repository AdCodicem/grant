// Calls the host's API on the same origin: the session cookie travels by itself, and
// every state-changing call carries the anti-forgery header the host requires.

/** An RFC 9457 problem details body, as the host answers errors. */
export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}

/** A call the host refused or failed. */
export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails | undefined;

  constructor(status: number, problem: ProblemDetails | undefined) {
    super(
      problem?.title ?? `The request failed with status ${String(status)}.`,
    );
    this.name = "ApiError";
    this.status = status;
    this.problem = problem;
  }

  /**
   * The messages for one field, from a validation problem. The host keys a value it
   * cannot bind by its JSON path (`$.host`), and a rule of a handler by its name
   * (`environment`).
   */
  fieldErrors(field: string): string[] {
    const errors = this.problem?.errors ?? {};
    return [...(errors[field] ?? []), ...(errors[`$.${field}`] ?? [])];
  }
}

type Method = "GET" | "POST" | "PUT";

async function request<T>(
  method: Method,
  url: string,
  body?: unknown,
): Promise<T> {
  const headers: Record<string, string> = { Accept: "application/json" };
  if (method !== "GET") {
    headers["X-CSRF"] = "1";
  }
  if (body !== undefined) {
    headers["Content-Type"] = "application/json";
  }

  const response = await fetch(url, {
    method,
    headers,
    credentials: "same-origin",
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
  });

  if (!response.ok) {
    throw new ApiError(response.status, await readProblem(response));
  }
  if (response.status === 204) {
    return undefined as T;
  }
  return (await response.json()) as T;
}

async function readProblem(
  response: Response,
): Promise<ProblemDetails | undefined> {
  const type = response.headers.get("Content-Type") ?? "";
  if (!type.includes("json")) {
    return undefined;
  }
  try {
    return (await response.json()) as ProblemDetails;
  } catch {
    return undefined;
  }
}

export const api = {
  get: <T>(url: string) => request<T>("GET", url),
  post: <T>(url: string, body?: unknown) => request<T>("POST", url, body),
  put: <T>(url: string, body: unknown) => request<T>("PUT", url, body),
};

/** A readable message for any error a call throws. */
export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const { problem } = error;
    const fields = Object.values(problem?.errors ?? {}).flat();
    return [problem?.detail ?? problem?.title ?? error.message, ...fields].join(
      " ",
    );
  }
  return error instanceof Error ? error.message : "Something went wrong.";
}
