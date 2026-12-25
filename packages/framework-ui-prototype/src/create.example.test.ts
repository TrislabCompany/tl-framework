// What a new prototype opens with: the files the command writes for the two starters' shapes. The command runs in Node,
// so the two things of the page that the written mock reads are stubbed.
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createPrototype } from "../cli/create.mjs";
import type { Route } from "./mock/http.js";
import { createMockFetch } from "./mock/mockApi.js";

let dir: string;
const write = (file: string, content: string) => {
  mkdirSync(path.dirname(path.join(dir, file)), { recursive: true });
  writeFileSync(path.join(dir, file), content);
};
const read = (file: string) => readFileSync(path.join(dir, file), "utf8");
const has = (file: string) => existsSync(path.join(dir, file));
const app = (folder: string, files: string[]) => {
  write(`${folder}/package.json`, JSON.stringify({ dependencies: { "@trislabcompany/framework-ui": "0.21.0" } }));
  for (const file of ["index.html", "src/main.tsx", ...files]) write(`${folder}/${file}`, "export {};\n");
  createPrototype({ dir });
};

const language = (lang: string) => vi.stubGlobal("document", { documentElement: { lang } });

/** The routes of the written handlers.ts, with the package's mock read from this repository's sources. */
async function routes(prototype: string): Promise<Route[]> {
  // The mock's files alone: the package's index would load the form and list kits, which need a real page.
  const mock = (name: string) => `export * from ${JSON.stringify(path.resolve(import.meta.dirname, "mock", name).split(path.sep).join("/"))};\n`;
  write("package-mock.ts", mock("http.ts") + mock("shell.ts"));
  const file = `${prototype}/src/prototype/handlers.ts`;
  write(file, read(file).replace('"@trislabcompany/framework-ui-prototype"', '"../../../../package-mock"'));
  return ((await import(/* @vite-ignore */ path.join(dir, file))) as { routes: Route[] }).routes;
}

async function api(prototype: string) {
  const real: typeof fetch = async () => new Response("real");
  const mock = createMockFetch({ delayMs: 0, routes: await routes(prototype) }, real, "http://app.test");
  return async (method: string, url: string, body?: unknown) => {
    const response = await mock(url, { method, body: body === undefined ? undefined : JSON.stringify(body) });
    return { status: response.status, body: response.status === 204 ? null : await response.json() };
  };
}

beforeEach(() => {
  dir = mkdtempSync(path.join(tmpdir(), "tl-example-"));
  write("ports.json", JSON.stringify({ ports: { app_prototype: 1234 } }));
  const stored = new Map<string, string>();
  vi.stubGlobal("sessionStorage", { getItem: (key: string) => stored.get(key) ?? null, setItem: (key: string, value: string) => stored.set(key, value) });
  language("en-US");
});
afterEach(() => {
  vi.unstubAllGlobals();
  rmSync(dir, { recursive: true, force: true });
});

describe("a new prototype of a SaaS dashboard", () => {
  const live = ["src/realtime/realtime-provider.tsx", "src/sse/sse-provider.tsx"];

  it("lays silent, connected providers over the app's live connections", () => {
    app("clients/dashboard", live);
    for (const file of live) {
      const text = read(`clients/dashboard-prototype/${file}`);
      expect(text).toContain('status: "connected"');
      expect(text).not.toMatch(/fetch\(|signalr"|new WebSocket|EventSource\(/i);
    }
    expect(read(`clients/dashboard-prototype/${live[0]}`)).toContain("export function RealtimeProvider(");
    expect(read(`clients/dashboard-prototype/${live[1]}`)).toContain("export function SseProvider(");
  });

  it("writes no provider the app does not have", () => {
    app("clients/dashboard", ["src/sse/sse-provider.tsx"]);
    expect(has("clients/dashboard-prototype/src/sse/sse-provider.tsx")).toBe(true);
    expect(has("clients/dashboard-prototype/src/realtime")).toBe(false);
  });

  it("lets the demo person see the overview's audits and usage", async () => {
    app("clients/dashboard", ["src/pages/overview.tsx"]);
    const call = await api("clients/dashboard-prototype");
    expect((await call("GET", "/api/v1/identity/permissions")).body).toEqual(["Permissions.AuditTrails.View", "Permissions.Billing.View"]);
    expect((await call("GET", "/api/items")).status).toBe(404);
  });
});

describe("a new prototype of a webapp", () => {
  it("has an example mock of the sample's items, which the demo person can change", async () => {
    app("web", ["src/features/items/api.ts"]);
    const call = await api("clients/web-prototype");
    expect((await call("GET", "/api/v1/identity/permissions")).body).toEqual(["Permissions.Items.Manage"]);
    const first = (await call("GET", "/api/items")).body as { id: number; name: string; done: boolean }[];
    expect(first).toHaveLength(2);

    expect((await call("POST", "/api/items", { name: "New" })).body).toEqual({ id: 3, name: "New", done: false });
    expect((await call("PUT", "/api/items/1", { name: first[0]?.name, done: false })).body).toMatchObject({ done: false });
    language("sl-SI");
    expect((await call("GET", "/api/items")).body).toMatchObject([{ name: "Naroči vzorce" }, {}, { name: "New" }]);
    expect((await call("PUT", "/api/items/2", { name: "Renamed" })).body).toEqual({ id: 2, name: "Renamed", done: false });
    expect((await call("PUT", "/api/items/9", { name: "x" })).status).toBe(404);
    expect((await call("DELETE", "/api/items/3")).status).toBe(204);
    expect((await call("GET", "/api/items")).body).toHaveLength(2);
  });

  it("has no example when the sample feature is gone", () => {
    app("web", []);
    const text = read("clients/web-prototype/src/prototype/handlers.ts");
    expect(text).not.toContain("items");
    expect(text).toContain("permissions: [],");
    expect(has("clients/web-prototype/src/sse")).toBe(false);
  });
});
