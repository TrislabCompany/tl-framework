import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { checkIndex } from "../cli/check-index.mjs";
import { createPrototype, main } from "../cli/create.mjs";

let dir: string;
const write = (file: string, content: unknown) => {
  mkdirSync(path.dirname(path.join(dir, file)), { recursive: true });
  writeFileSync(path.join(dir, file), typeof content === "string" ? content : JSON.stringify(content));
};
const read = (file: string) => readFileSync(path.join(dir, file), "utf8");
const app = (folder: string, pkg: object) => {
  write(`${folder}/package.json`, pkg);
  write(`${folder}/index.html`, `<script type="module" src="/src/main.tsx"></script>\n`);
  write(`${folder}/src/main.tsx`, "export {};\n");
};
const framework = { "@trislabcompany/framework-ui": "0.21.0" };

beforeEach(() => {
  dir = mkdtempSync(path.join(tmpdir(), "tl-create-"));
  write("ports.json", { block: 7, ports: { app_prototype: 1234, admin_prototype: 1235 } });
});
afterEach(() => rmSync(dir, { recursive: true, force: true }));

describe("creating a prototype", () => {
  it("lays it over clients/dashboard of a SaaS product", () => {
    app("clients/dashboard", {
      name: "p-dashboard",
      dependencies: { ...framework, "react-router-dom": "^7.0.0" },
      devDependencies: { vite: "^8.0.0", eslint: "^10.0.0" },
      overrides: { a: "1" },
    });
    write("clients/dashboard/.npmrc", "registry-line\n");
    const result = createPrototype({ dir });
    expect(result).toMatchObject({ port: 1234, app: "dashboard", base: "clients/dashboard", warnings: [] });
    const pkg = JSON.parse(read("clients/dashboard-prototype/package.json"));
    expect(pkg.name).toBe("p-dashboard-prototype");
    expect(pkg.dependencies).toMatchObject({ ...framework, "@trislabcompany/framework-ui-prototype": "0.21.0", "react-router": "^7.0.0" });
    expect(pkg.devDependencies).toEqual({ vite: "^8.0.0" });
    expect(pkg.overrides).toEqual({ a: "1" });
    expect(read("clients/dashboard-prototype/vite.config.ts")).toContain(`base: "../dashboard", app: "dashboard"`);
    expect(read("clients/dashboard-prototype/src/main.tsx")).toContain(`import "../../dashboard/src/main";`);
    expect(JSON.parse(read("clients/dashboard-prototype/tsconfig.json")).compilerOptions.paths["@/*"]).toEqual(["./src/*", "../dashboard/src/*"]);
    expect(read("clients/dashboard-prototype/index.html")).toBe(read("clients/dashboard/index.html"));
    expect(read("clients/dashboard-prototype/.npmrc")).toBe("registry-line\n");
    expect(existsSync(path.join(dir, "clients/dashboard-prototype/src/prototype/handlers.ts"))).toBe(true);
  });

  it("lays it over web of a webapp, with its package manager", () => {
    app("web", { name: "p-web", packageManager: "pnpm@10.0.0", dependencies: { ...framework, "react-router": "8.0.0" }, pnpm: { overrides: {} } });
    const result = createPrototype({ dir });
    expect(result).toMatchObject({ app: "web", base: "web" });
    const pkg = JSON.parse(read("clients/web-prototype/package.json"));
    expect(pkg).toMatchObject({ name: "p-web-prototype", packageManager: "pnpm@10.0.0", pnpm: { overrides: {} } });
    expect(read("clients/web-prototype/vite.config.ts")).toContain(`base: "../../web"`);
    expect(read("clients/web-prototype/src/main.tsx")).toContain(`import "../../../web/src/main";`);
  });

  // A CSS @import does not go through the overlay: without its own stylesheet a prototype's theme.css is never read.
  it.each([
    ["clients/dashboard", "src/styles/globals.css", "src/styles/theme.css", "../../../dashboard/src", ".."],
    ["web", "src/styles.css", "src/theme.css", "../../../web/src", "."],
  ])("writes the stylesheet that loads the prototype's theme over %s", (base, sheet, theme, appSource, ownSource) => {
    app(base, { dependencies: framework });
    write(`${base}/${sheet}`, `@import "tailwindcss";\n`);
    const { app: name } = createPrototype({ dir });
    const css = read(`clients/${name}-prototype/${sheet}`);
    expect(css.match(/@import "[^"]+";/g)).toEqual([
      `@import "${appSource.slice(0, -"/src".length)}/${sheet}";`,
      `@import "@trislabcompany/framework-ui-prototype/styles.css";`,
      `@import "./theme.css";`,
    ]);
    expect(css).toContain(`@source "${appSource}";\n@source "${ownSource}";`);
    expect(read(`clients/${name}-prototype/${theme}`)).toContain("--primary");
  });

  it("writes no stylesheet for an app that has none of the starters'", () => {
    app("web", { dependencies: framework });
    createPrototype({ dir });
    expect(existsSync(path.join(dir, "clients/web-prototype/src/styles.css"))).toBe(false);
    expect(existsSync(path.join(dir, "clients/web-prototype/src/theme.css"))).toBe(false);
  });

  it.each([
    ["without a stylesheet or providers", []],
    ["with both", ["src/styles.css", "src/sse/sse-provider.tsx", "src/realtime/realtime-provider.tsx"]],
  ])("writes an index that passes its own check, and sends agents to it, %s", (_, extra) => {
    app("web", { dependencies: framework });
    for (const file of extra) write(`web/${file}`, "");
    createPrototype({ dir });
    expect(checkIndex(path.join(dir, "clients/web-prototype"))).toMatchObject({ missing: [], stale: [] });
    expect(read("clients/web-prototype/INDEX.md")).not.toContain("undefined");
    expect(read("clients/web-prototype/AGENTS.md")).toContain("INDEX.md");
    expect(read("clients/web-prototype/CLAUDE.md")).toBe("@AGENTS.md\n");
    expect(JSON.parse(read("clients/web-prototype/package.json")).scripts.typecheck).toContain("check-index");
  });

  it("takes the base and the name it is given", () => {
    app("clients/admin", { dependencies: framework });
    expect(createPrototype({ dir, base: "clients/admin" })).toMatchObject({ app: "admin", port: 1235 });
    expect(createPrototype({ dir, base: "clients/admin", app: "portal" })).toMatchObject({ app: "portal", port: 1234 });
  });

  it.each([
    [{ block: 7, ports: {} }, /no port "app_prototype".*position in the product's block is 26 \(block 7: 20726\)/],
    [{ ports: {} }, /position in the product's block is 26\.$/],
  ])("refuses a ports.json without the port and says which to add, writing nothing", (ports, message) => {
    app("web", { dependencies: framework });
    write("ports.json", ports);
    expect(() => createPrototype({ dir })).toThrow(message);
    expect(existsSync(path.join(dir, "clients/web-prototype"))).toBe(false);
  });

  it("refuses what it cannot build on, and never overwrites", () => {
    expect(() => createPrototype({ dir })).toThrow(/give --base/);
    write("web/package.json", { dependencies: framework });
    expect(() => createPrototype({ dir })).toThrow(/index\.html is missing/);
    app("web", { dependencies: {} });
    expect(() => createPrototype({ dir })).toThrow(/does not depend on @trislabcompany\/framework-ui/);
    app("web", { dependencies: framework });
    expect(() => createPrototype({ dir, app: "Web App" })).toThrow(/Not an app name/);
    createPrototype({ dir });
    expect(() => createPrototype({ dir })).toThrow(/exists already/);
    rmSync(path.join(dir, "ports.json"));
    expect(() => createPrototype({ dir, app: "other" })).toThrow(/No ports\.json/);
  });

  it("answers the command line with an exit code", () => {
    const log = vi.spyOn(console, "log").mockImplementation(() => {});
    const error = vi.spyOn(console, "error").mockImplementation(() => {});
    app("web", { dependencies: framework });
    expect(main(["--dir", dir])).toBe(0);
    expect(log).toHaveBeenCalledWith(expect.stringContaining("port 1234"));
    expect(main(["--dir", dir])).toBe(1);
    expect(main(["--unknown"])).toBe(1);
    expect(main(["--help"])).toBe(0);
    expect(error).toHaveBeenCalledTimes(2);
  });
});
