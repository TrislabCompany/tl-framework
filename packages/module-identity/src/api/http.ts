import { createApiClient, type ApiClient } from "@trislabcompany/framework-ui";

// The client every call of the module goes through: the one the product gives IdentityProvider (the
// same one its SessionProvider reads with), or a default one on /api/v1 of the page's own origin,
// through the product's BFF. The module never handles a token (security.md).
let configured: ApiClient | undefined;

export function setIdentityApiClient(client: ApiClient | undefined): void {
  configured = client;
}

export function identityApiClient(): ApiClient {
  configured ??= createApiClient();
  return configured;
}

type Method = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";

export interface CallOptions {
  method?: Method;
  /** The request's body, sent as JSON. */
  body?: unknown;
  headers?: Record<string, string>;
  signal?: AbortSignal;
}

/** One call to the API: `path` is under /api/v1, such as `/identity/users/search?PageNumber=1`. */
export function apiFetch<T = unknown>(path: string, options: CallOptions = {}): Promise<T> {
  const client = identityApiClient();
  const request = { headers: options.headers, signal: options.signal };
  switch (options.method ?? "GET") {
    case "GET":
      return client.get<T>(path, request);
    case "DELETE":
      return client.delete<T>(path, request);
    case "POST":
      return client.post<T>(path, options.body, request);
    case "PUT":
      return client.put<T>(path, options.body, request);
    case "PATCH":
      return client.patch<T>(path, options.body, request);
  }
}
