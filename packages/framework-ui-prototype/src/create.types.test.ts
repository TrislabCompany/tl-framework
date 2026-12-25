// The files the command writes are TypeScript the product type-checks: check them here, strictly, against this package's
// sources and against live-connection contexts of the SaaS starter's shape.
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { tmpdir } from "node:os";
import path from "node:path";
import type TypeScript from "typescript";
import { afterAll, describe, expect, it } from "vitest";
import { createPrototype } from "../cli/create.mjs";

// Required, not imported: Vite would transform the whole compiler and warn that it ships no source map.
const ts = createRequire(import.meta.url)("typescript") as typeof TypeScript;
const root = path.resolve(import.meta.dirname, "..");
const dir = mkdtempSync(path.join(tmpdir(), "tl-types-"));
const write = (file: string, content: string) => {
  mkdirSync(path.dirname(path.join(dir, file)), { recursive: true });
  writeFileSync(path.join(dir, file), content);
};
afterAll(() => rmSync(dir, { recursive: true, force: true }));

const CONTEXTS = {
  "src/realtime/realtime-context.ts": `import { createContext } from "react";
export type RealtimeContextValue = {
  status: "idle" | "connecting" | "connected" | "reconnecting" | "error";
  on: <T = unknown>(event: string, handler: (payload: T) => void) => () => void;
  invoke: (method: string, ...args: unknown[]) => Promise<void>;
};
export const RealtimeContext = createContext<RealtimeContextValue | null>(null);
`,
  "src/sse/sse-context.ts": `import { createContext } from "react";
export type SseStatusValue = { status: "idle" | "connecting" | "connected" | "reconnecting" | "error"; eventCount: number };
export type SseEventsValue = { events: { id: string }[] };
export const SseStatusContext = createContext<SseStatusValue | null>(null);
export const SseEventsContext = createContext<SseEventsValue | null>(null);
`,
};

describe("the written files", () => {
  it("type-check for an app with everything the command looks for", { timeout: 60_000 }, () => {
    write("ports.json", JSON.stringify({ ports: { app_prototype: 1234 } }));
    write("web/package.json", JSON.stringify({ dependencies: { "@trislabcompany/framework-ui": "0.21.0" } }));
    const app = ["index.html", "src/main.tsx", "src/pages/overview.tsx", "src/features/items/api.ts", "src/realtime/realtime-provider.tsx", "src/sse/sse-provider.tsx"];
    for (const file of app) write(`web/${file}`, "export {};\n");
    for (const [file, content] of Object.entries(CONTEXTS)) write(`web/${file}`, content);
    createPrototype({ dir });

    const own = path.join(dir, "clients/web-prototype/src");
    const files = ["prototype/handlers.ts", "prototype/install.ts", "realtime/realtime-provider.tsx", "sse/sse-provider.tsx"].map((f) => path.join(own, f));
    const config = ts.readConfigFile(path.join(root, "tsconfig.json"), ts.sys.readFile).config as { compilerOptions: { paths: Record<string, string[]> } };
    const paths = Object.fromEntries(Object.entries(config.compilerOptions.paths).map(([name, to]) => [name, to.map((t) => path.join(root, t))]));
    const { options } = ts.convertCompilerOptionsFromJson(config.compilerOptions, root);
    const program = ts.createProgram(files, {
      ...options,
      noEmit: true,
      typeRoots: [path.join(root, "node_modules/@types")],
      paths: { ...paths, "@/*": [path.join(own, "*"), path.join(dir, "web/src/*")], "@trislabcompany/framework-ui-prototype": [path.join(root, "src/index.ts")] },
    });
    expect(ts.getPreEmitDiagnostics(program).map((d) => `${d.file?.fileName}: ${ts.flattenDiagnosticMessageText(d.messageText, "\n")}`)).toEqual([]);
  });
});
