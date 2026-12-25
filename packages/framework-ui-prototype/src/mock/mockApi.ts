// The browser plays the backend. The app's shell and pages call /bff and /api as they do against the real host; this
// answers those calls from memory. Nothing here is a contract: where the real API answers differently, it wins.
import { problem, type Route } from "./http.js";

export interface MockApiOptions {
  /** The product's routes and the shell's (`shellRoutes`). The first that matches answers, so put your own first. */
  routes: Route[];
  /** How long an answer takes, in milliseconds. Default 120. */
  delayMs?: number;
}

/** The live and long-lived transports have no server here; the app shows its offline state. */
const REFUSED = /^\/api\/v1\/(sse|realtime)\/|\/negotiate/;

/**
 * A `fetch` that answers the calls to `/api/`, `/bff/` and any address a route matches, and hands every other call to
 * `realFetch`. A call under `/api/` or `/bff/` that no route knows answers 404.
 */
export function createMockFetch(options: MockApiOptions, realFetch: typeof fetch, origin: string): typeof fetch {
  const delayMs = options.delayMs ?? 120;
  return async (input, init) => {
    const request = new Request(typeof input === "string" ? new URL(input, origin) : input, init);
    const url = new URL(request.url, origin);
    if (url.origin !== origin) return realFetch(input, init);
    const route = options.routes.find((r) => r.method === request.method && r.pattern.test(url.pathname));
    const backend = url.pathname.startsWith("/api/") || url.pathname.startsWith("/bff/");
    if (!route && !backend) return realFetch(input, init);
    if (REFUSED.test(url.pathname)) throw new TypeError("No live connection in the prototype");
    if (!route) return problem(404, `${request.method} ${url.pathname} is not part of the prototype.`);
    let body: unknown;
    if (request.headers.get("Content-Type")?.startsWith("multipart/")) {
      body = await request.formData();
    } else {
      const text = await request.text();
      try {
        body = text ? JSON.parse(text) : undefined;
      } catch {
        body = text;
      }
    }
    await new Promise((resolve) => setTimeout(resolve, delayMs));
    return route.handle({ url, body, headers: request.headers });
  };
}

/** Puts the mock in front of the page's `fetch`. Call it before the app starts. */
export function installMockApi(options: MockApiOptions): void {
  window.fetch = createMockFetch(options, window.fetch.bind(window), window.location.origin);
}
