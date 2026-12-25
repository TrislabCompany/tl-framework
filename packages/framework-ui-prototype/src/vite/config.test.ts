import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { prototypeConfig, prototypePort } from "./config.js";

let dir: string;
const root = () => path.join(dir, "clients/dashboard-prototype");
const ports = (value: Record<string, number>) => writeFileSync(path.join(dir, "ports.json"), JSON.stringify({ block: 7, ports: value }));

beforeEach(() => {
  dir = mkdtempSync(path.join(tmpdir(), "tl-config-"));
  mkdirSync(root(), { recursive: true });
  writeFileSync(path.join(root(), "package.json"), JSON.stringify({ dependencies: { react: "1" } }));
});
afterEach(() => rmSync(dir, { recursive: true, force: true }));

const config = (command: "serve" | "build", app = "dashboard") => prototypeConfig({ command, root: root(), base: "../dashboard", app });

describe("a prototype's config", () => {
  it("takes the port from the product's ports.json", () => {
    ports({ app_prototype: 1234, admin_prototype: 1235 });
    expect(config("serve").server).toMatchObject({ port: 1234, strictPort: true });
    expect(config("serve").preview).toMatchObject({ port: 1234 });
    expect(config("serve", "admin").server?.port).toBe(1235);
  });

  it("says which port is missing", () => {
    ports({ app: 1 });
    expect(() => config("serve")).toThrow(/no port "app_prototype".*26/);
    expect(() => prototypePort(path.join(dir, "ports.json"), "admin")).toThrow(/"admin_prototype".*27/);
    expect(() => prototypePort(path.join(dir, "none.json"), "web")).toThrow(/No .*none\.json/);
  });

  it("needs no port to build", () => {
    expect(config("build").server?.port).toBeUndefined();
  });

  it("serves the app's public files until the prototype has its own", () => {
    expect(config("build").publicDir).toBe(path.join(dir, "clients/dashboard/public"));
    mkdirSync(path.join(root(), "public"));
    expect(config("build").publicDir).toBe(path.join(root(), "public"));
  });

  it("keeps one copy of the prototype's packages", () => {
    expect(config("build").resolve?.dedupe).toEqual(["react"]);
  });
});
