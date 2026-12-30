// The browser's way to report an error it hit (ADR-017): a small POST to the product's BFF (`/bff/client-errors`), which
// logs it. The report holds the message, the stack, the component stack, where it happened and the app's version, and
// nothing else: no cookie value, no form data, no query string. It never throws, never reports its own failure and
// sends at most a few reports per page load, so a broken page can't flood the BFF.

import { CSRF_HEADER } from "./apiClient";

/** The BFF's route for the front end's errors. */
export const CLIENT_ERRORS_PATH = "/bff/client-errors";

/** Where an error was caught; the BFF accepts exactly these (anything else is `other`). */
export type ClientErrorSource = "error-boundary" | "window-error" | "unhandled-rejection" | "api-call" | "other";

/** The reports one page load may send; the next ones are dropped. */
export const MAX_REPORTS_PER_PAGE = 10;

// Cut to fit the BFF's body limit (8192 bytes by default); the BFF's own limits are 1000 and 4000 characters.
const LIMITS = { message: 1000, stack: 3000, componentStack: 2000, route: 200, appVersion: 50 } as const;
const MAX_BODY_BYTES = 7000;
const bytes = (text: string): number => new TextEncoder().encode(text).length;

export interface ClientErrorReporterOptions {
  /** Off sends nothing. Default: on, except under a test runner (`NODE_ENV=test`). */
  enabled?: boolean;
  /** The fetch to use; default the global one. */
  fetch?: typeof globalThis.fetch;
  /** The BFF's route; default `/bff/client-errors`. */
  endpoint?: string;
  /** The reports one page load may send; default 10. */
  maxReports?: number;
  /** The app's version, sent with every report. */
  appVersion?: string;
  /** The page's route; default the path of `location` (no query, no fragment). */
  route?: () => string;
}

export interface ClientErrorReporter {
  /** Reports an error once per page load; never throws. */
  report(error: unknown, source?: ClientErrorSource, componentStack?: string): void;
  /** The number of reports sent so far. */
  readonly sent: number;
}

function underTest(): boolean {
  const env = (globalThis as { process?: { env?: Record<string, string | undefined> } }).process?.env;
  return env?.NODE_ENV === "test";
}

const cut = (text: string | undefined, length: number): string => (text ?? "").slice(0, length);

/** The path of an address or a route, without its query string and fragment. */
export function pathOnly(route: string): string {
  const end = route.search(/[?#]/);
  return end >= 0 ? route.slice(0, end) : route;
}

function currentRoute(): string {
  const location = (globalThis as { location?: { pathname?: string } }).location;
  return location?.pathname ?? "";
}

function describe(error: unknown): { message: string; stack?: string } {
  if (error instanceof Error) return { message: error.message || error.name, stack: error.stack };
  if (typeof error === "string") return { message: error };
  try {
    return { message: JSON.stringify(error) ?? String(error) };
  } catch {
    return { message: String(error) };
  }
}

export function createClientErrorReporter(options: ClientErrorReporterOptions = {}): ClientErrorReporter {
  const enabled = options.enabled ?? !underTest();
  const endpoint = options.endpoint ?? CLIENT_ERRORS_PATH;
  const max = options.maxReports ?? MAX_REPORTS_PER_PAGE;
  const seen = new Set<string>();
  let sent = 0;

  return {
    get sent() {
      return sent;
    },
    report(error, source = "other", componentStack) {
      if (!enabled || sent >= max) return;
      try {
        const { message, stack } = describe(error);
        const key = `${source}|${message}`;
        if (!message.trim() || seen.has(key)) return;
        seen.add(key);

        const doFetch = options.fetch ?? globalThis.fetch;
        if (typeof doFetch !== "function") return;

        const report: Record<string, string> = {
          message: cut(message, LIMITS.message),
          source,
          route: cut(pathOnly((options.route ?? currentRoute)()), LIMITS.route),
        };
        if (stack) report.stack = cut(stack, LIMITS.stack);
        if (componentStack) report.componentStack = cut(componentStack, LIMITS.componentStack);
        if (options.appVersion) report.appVersion = cut(options.appVersion, LIMITS.appVersion);

        let body = JSON.stringify(report);
        // The BFF counts bytes, not characters: accented letters take two or three, and quotes and line breaks are
        // escaped. Drop the component stack, then the stack, then shorten the message, until it fits.
        if (bytes(body) > MAX_BODY_BYTES) {
          delete report.componentStack;
          body = JSON.stringify(report);
        }
        if (bytes(body) > MAX_BODY_BYTES) {
          delete report.stack;
          body = JSON.stringify(report);
        }
        while (bytes(body) > MAX_BODY_BYTES && report.message.length > 50) {
          report.message = report.message.slice(0, Math.floor(report.message.length / 2));
          body = JSON.stringify(report);
        }

        sent += 1;
        // The reporter's own failure is never reported (that would loop): it is swallowed here.
        void Promise.resolve(
          doFetch(endpoint, {
            method: "POST",
            headers: { "Content-Type": "application/json", [CSRF_HEADER]: "1" },
            body,
            credentials: "same-origin",
            keepalive: true,
          }),
        )
          .catch(() => undefined);
      } catch {
        // Never throws: a failing report is dropped.
      }
    },
  };
}

/** What `installClientErrorReporting` listens on: a window, or any event target in a test. */
export type ErrorEventTarget = Pick<EventTarget, "addEventListener" | "removeEventListener">;

export interface InstallClientErrorReportingOptions extends ClientErrorReporterOptions {
  /** Where to listen; default `window`. */
  target?: ErrorEventTarget;
  /** The reporter to use; default a new one from the options. */
  reporter?: ClientErrorReporter;
}

/**
 * One call at start-up: reports the window's `error` and `unhandledrejection` events. Returns the reporter (for an
 * error boundary) and a function that removes the listeners.
 */
export function installClientErrorReporting(options: InstallClientErrorReportingOptions = {}): {
  reporter: ClientErrorReporter;
  uninstall: () => void;
} {
  const reporter = options.reporter ?? createClientErrorReporter(options);
  const target = options.target ?? (globalThis as { window?: ErrorEventTarget }).window;
  if (!target) return { reporter, uninstall: () => undefined };

  const onError = (event: Event) => {
    const e = event as Event & { error?: unknown; message?: string };
    reporter.report(e.error ?? e.message ?? "Unknown error", "window-error");
  };
  const onRejection = (event: Event) => {
    reporter.report((event as Event & { reason?: unknown }).reason ?? "Unhandled promise rejection", "unhandled-rejection");
  };
  target.addEventListener("error", onError);
  target.addEventListener("unhandledrejection", onRejection);
  return {
    reporter,
    uninstall: () => {
      target.removeEventListener("error", onError);
      target.removeEventListener("unhandledrejection", onRejection);
    },
  };
}
