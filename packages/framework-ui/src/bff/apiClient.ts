// The browser's only way to the API: through the product's BFF on its own origin. The BFF holds the tokens in its
// session and sends the browser an httpOnly cookie; this client never reads, stores or sends a token. Every unsafe
// call carries the X-CSRF header, which a cross-site form can't set, so the BFF refuses a forged one.

/** The antiforgery header the BFF requires on every unsafe call (any value). */
export const CSRF_HEADER = "X-CSRF";

/** A failed call, read from the API's ProblemDetails answer. */
export class ApiError extends Error {
  constructor(
    /** The HTTP status; 0 when the call never got an answer (offline, aborted). */
    readonly status: number,
    message: string,
    readonly details: {
      /** The error's code, such as `Identity.SsoRequired`, when the API sent one. */
      code?: string;
      /** The localized title and detail the API sent. */
      title?: string;
      detail?: string;
      /** The error's values (`errors[0]` of `Identity.SsoRequired` is the provider). */
      errors?: string[];
      /** The validation messages by field, for a 400 from a validator. */
      fieldErrors?: Record<string, string[]>;
      /** The id support quotes. */
      traceId?: string;
    } = {},
  ) {
    super(message);
    this.name = "ApiError";
  }

  get code(): string | undefined {
    return this.details.code;
  }

  get traceId(): string | undefined {
    return this.details.traceId;
  }

  /** The text to show: the API's localized detail or title, else the message. */
  get display(): string {
    return this.details.detail ?? this.details.title ?? this.message;
  }
}

/** Any rejection as an ApiError, so a page has one error type to show. */
export function asApiError(error: unknown): ApiError {
  if (error instanceof ApiError) return error;
  return new ApiError(0, error instanceof Error ? error.message : String(error));
}

/** The ApiError of an answer that isn't ok, with what its ProblemDetails body says. */
export async function apiErrorFrom(method: string, path: string, response: Response): Promise<ApiError> {
  const details: ApiError["details"] = {};
  try {
    const body = (await response.json()) as Record<string, unknown>;
    if (typeof body.code === "string") details.code = body.code;
    if (typeof body.title === "string") details.title = body.title;
    if (typeof body.detail === "string") details.detail = body.detail;
    if (typeof body.traceId === "string") details.traceId = body.traceId;
    if (Array.isArray(body.errors)) {
      details.errors = body.errors.filter((e): e is string => typeof e === "string");
    } else if (body.errors && typeof body.errors === "object") {
      details.fieldErrors = body.errors as Record<string, string[]>;
    }
  } catch {
    // An answer without a JSON body: only the status is known.
  }
  return new ApiError(response.status, `${method} ${path}: ${response.status}`, details);
}

export type QueryValue = string | number | boolean | null | undefined | readonly (string | number)[];

export interface RequestOptions {
  /** Query parameters; null and undefined are left out, an array repeats the name. */
  query?: Record<string, QueryValue>;
  signal?: AbortSignal;
  /** Extra headers, such as `Idempotency-Key`. */
  headers?: Record<string, string>;
}

export interface ApiClient {
  get<T>(path: string, options?: RequestOptions): Promise<T>;
  post<T = void>(path: string, body?: unknown, options?: RequestOptions): Promise<T>;
  put<T = void>(path: string, body?: unknown, options?: RequestOptions): Promise<T>;
  patch<T = void>(path: string, body?: unknown, options?: RequestOptions): Promise<T>;
  delete<T = void>(path: string, options?: RequestOptions): Promise<T>;
}

export interface ApiClientOptions {
  /** The prefix of every path; `/api/v1` by default. It stays on the page's own origin. */
  baseUrl?: string;
  fetch?: typeof fetch;
  /** Called on a 401: the BFF session ended (signed out elsewhere, expired, revoked). */
  onUnauthorized?: (error: ApiError) => void;
}

const UNSAFE = new Set(["POST", "PUT", "PATCH", "DELETE"]);

/** Builds the path with its query string. */
export function withQuery(path: string, query?: Record<string, QueryValue>): string {
  if (!query) return path;
  const params = new URLSearchParams();
  for (const [name, value] of Object.entries(query)) {
    if (value === null || value === undefined) continue;
    if (Array.isArray(value)) {
      for (const item of value) params.append(name, String(item));
    } else {
      params.append(name, String(value));
    }
  }
  const text = params.toString();
  return text ? `${path}${path.includes("?") ? "&" : "?"}${text}` : path;
}

/** A client for the API behind the product's BFF. */
export function createApiClient(options: ApiClientOptions = {}): ApiClient {
  const baseUrl = (options.baseUrl ?? "/api/v1").replace(/\/$/, "");
  if (/^[a-z][a-z0-9+.-]*:|^\/\//i.test(baseUrl)) {
    // Another origin would get no cookie and would bypass the BFF; a token would then be needed, which the
    // browser never holds (ADR-015).
    throw new Error("The API client calls its own origin only: pass a path such as /api/v1.");
  }

  async function send<T>(method: string, path: string, body: unknown, request: RequestOptions = {}): Promise<T> {
    const url = withQuery(`${baseUrl}${path.startsWith("/") ? path : `/${path}`}`, request.query);
    const headers: Record<string, string> = { Accept: "application/json", ...request.headers };
    if (UNSAFE.has(method)) headers[CSRF_HEADER] = "1";
    if (body !== undefined) headers["Content-Type"] = "application/json";

    let response: Response;
    try {
      response = await (options.fetch ?? fetch)(url, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
        credentials: "same-origin",
        signal: request.signal,
      });
    } catch (error) {
      throw asApiError(error);
    }

    if (!response.ok) {
      const error = await apiErrorFrom(method, path, response);
      if (response.status === 401) options.onUnauthorized?.(error);
      throw error;
    }
    // An empty body (204, or a 200 without content) is undefined; read as text first, so it never fails to parse.
    const text = response.status === 204 ? "" : await response.text();
    if (!text) return undefined as T;
    const type = response.headers.get("Content-Type") ?? "";
    return (type.includes("json") ? JSON.parse(text) : text) as T;
  }

  return {
    get: (path, request) => send("GET", path, undefined, request),
    post: (path, body, request) => send("POST", path, body, request),
    put: (path, body, request) => send("PUT", path, body, request),
    patch: (path, body, request) => send("PATCH", path, body, request),
    delete: (path, request) => send("DELETE", path, undefined, request),
  };
}
