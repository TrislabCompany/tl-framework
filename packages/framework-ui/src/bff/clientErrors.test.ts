import { describe, expect, it, vi } from "vitest";
import { CLIENT_ERRORS_PATH, MAX_REPORTS_PER_PAGE, createClientErrorReporter, installClientErrorReporting, pathOnly } from "./clientErrors";
import { reportRenderError } from "./ClientErrorBoundary";

function setup(options: Parameters<typeof createClientErrorReporter>[0] = {}) {
  const fetch = vi.fn(async () => new Response(null, { status: 204 })) as unknown as typeof globalThis.fetch;
  const reporter = createClientErrorReporter({ enabled: true, fetch, route: () => "/invoices/42?token=secret#frag", ...options });
  const calls = () => (fetch as unknown as ReturnType<typeof vi.fn>).mock.calls as [string, RequestInit][];
  const body = (i = 0) => JSON.parse(calls()[i][1].body as string) as Record<string, string>;
  return { fetch, reporter, calls, body };
}

describe("createClientErrorReporter", () => {
  it("posts the report to the BFF with the CSRF header and no query string in the route", () => {
    const { reporter, calls, body } = setup({ appVersion: "1.2.3" });

    reporter.report(new Error("boom"), "window-error");

    const [url, init] = calls()[0];
    expect(url).toBe(CLIENT_ERRORS_PATH);
    expect(init.method).toBe("POST");
    expect((init.headers as Record<string, string>)["X-CSRF"]).toBe("1");
    expect(init.credentials).toBe("same-origin");
    expect(body()).toMatchObject({ message: "boom", source: "window-error", route: "/invoices/42", appVersion: "1.2.3" });
    expect(init.body).not.toContain("secret");
    expect(init.body).not.toContain("frag");
  });

  it("sends only message, stack, component stack, source, route and version: no cookie, no form data", () => {
    const { reporter, body } = setup();

    reporter.report(new Error("boom"), "error-boundary", "\n  at Page");

    expect(Object.keys(body()).sort()).toEqual(["componentStack", "message", "route", "source", "stack"]);
  });

  it("sends nothing when disabled, and nothing under a test runner by default", () => {
    const off = setup({ enabled: false });
    off.reporter.report(new Error("boom"));
    expect(off.fetch).not.toHaveBeenCalled();

    const fetch = vi.fn() as unknown as typeof globalThis.fetch;
    createClientErrorReporter({ fetch }).report(new Error("boom"));
    expect(fetch).not.toHaveBeenCalled();
  });

  it("sends the same error once, and at most ten reports per page load", () => {
    const { reporter, fetch } = setup();

    reporter.report(new Error("same"));
    reporter.report(new Error("same"));
    expect(fetch).toHaveBeenCalledTimes(1);

    for (let i = 0; i < 30; i++) reporter.report(new Error(`different ${i}`));
    expect(fetch).toHaveBeenCalledTimes(MAX_REPORTS_PER_PAGE);
    expect(reporter.sent).toBe(MAX_REPORTS_PER_PAGE);
  });

  it("cuts every field to its limit and keeps the body small", () => {
    const { reporter, calls, body } = setup({ appVersion: "v".repeat(200) });
    const error = new Error("m".repeat(5000));
    error.stack = "s".repeat(20000);

    reporter.report(error, "window-error", "c".repeat(20000));

    expect(body().message).toHaveLength(1000);
    expect(body().appVersion).toHaveLength(50);
    expect((calls()[0][1].body as string).length).toBeLessThan(7001);
  });

  it("keeps the body under the BFF's byte limit when the text is not ASCII", () => {
    const { reporter, calls } = setup();
    const error = new Error("č".repeat(1000));
    error.stack = "š".repeat(3000);

    reporter.report(error, "window-error", "ž\n".repeat(1000));

    expect(new TextEncoder().encode(calls()[0][1].body as string).length).toBeLessThanOrEqual(8192);
  });

  it("never throws and never reports its own failure, whether fetch rejects or throws", async () => {
    const rejecting = vi.fn(async () => {
      throw new Error("offline");
    }) as unknown as typeof globalThis.fetch;
    const throwing = vi.fn(() => {
      throw new Error("sync");
    }) as unknown as typeof globalThis.fetch;

    const a = createClientErrorReporter({ enabled: true, fetch: rejecting, route: () => "/" });
    const b = createClientErrorReporter({ enabled: true, fetch: throwing, route: () => "/" });

    expect(() => a.report(new Error("x"))).not.toThrow();
    expect(() => b.report(new Error("y"))).not.toThrow();
    await new Promise((r) => setTimeout(r, 0));
    expect(rejecting).toHaveBeenCalledTimes(1);
  });

  it("reports a thrown string or object as text", () => {
    const { reporter, body } = setup();
    reporter.report({ code: 7 });
    expect(body().message).toBe('{"code":7}');
  });
});

describe("installClientErrorReporting", () => {
  it("reports window errors and unhandled rejections, and stops after uninstall", () => {
    const target = new EventTarget();
    const { fetch } = setup();
    const { uninstall } = installClientErrorReporting({ enabled: true, fetch, target, route: () => "/" });

    target.dispatchEvent(Object.assign(new Event("error"), { error: new Error("one") }));
    target.dispatchEvent(Object.assign(new Event("unhandledrejection"), { reason: new Error("two") }));
    expect(fetch).toHaveBeenCalledTimes(2);

    uninstall();
    target.dispatchEvent(Object.assign(new Event("error"), { error: new Error("three") }));
    expect(fetch).toHaveBeenCalledTimes(2);
  });
});

describe("reportRenderError", () => {
  it("reports an error boundary's error with its component stack", () => {
    const { reporter, body } = setup();

    reportRenderError(reporter)(new Error("render"), { componentStack: "\n  at Widget" });

    expect(body()).toMatchObject({ source: "error-boundary", componentStack: "\n  at Widget" });
  });
});

describe("pathOnly", () => {
  it("cuts the query string and the fragment", () => {
    expect(pathOnly("/a/b?x=1#y")).toBe("/a/b");
    expect(pathOnly("/a#y")).toBe("/a");
    expect(pathOnly("/a")).toBe("/a");
  });
});
