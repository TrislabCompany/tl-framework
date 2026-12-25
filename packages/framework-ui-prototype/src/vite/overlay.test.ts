import { mkdirSync, mkdtempSync, realpathSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { build, type Rolldown } from "vite";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { prototypeOverlay } from "./overlay.js";

// A small app and a prototype over it, built by Vite itself.
let dir: string;
const write = (file: string, content: string) => {
  mkdirSync(path.dirname(path.join(dir, file)), { recursive: true });
  writeFileSync(path.join(dir, file), content);
};
const own = () => path.join(dir, "prototype/src");
const base = () => path.join(dir, "app/src");

beforeAll(() => {
  dir = realpathSync(mkdtempSync(path.join(tmpdir(), "tl-overlay-")));
  write("app/src/main.ts", `import { a } from "@/a";\nimport { b } from "./b";\nimport { c } from "@/c";\nimport { name } from "dep";\nimport "./style.css";\nconsole.log(a, b, c, name);\n`);
  write("app/src/a.ts", `export const a = "app-a";\n`);
  write("app/src/b.ts", `export const b = "app-b";\n`);
  write("app/src/c.ts", `export const c = "app-c";\n`);
  write("app/src/style.css", `.app { display: block; }\n`);
  write("prototype/src/main.tsx", `import "../../app/src/main";\n`);
  write("prototype/src/a.ts", `export const a = "prototype-a";\n`);
  write("prototype/src/b.ts", `export const b = "prototype-b";\n`);
  // The package is only in the prototype's node_modules; the app has none installed.
  write("prototype/node_modules/dep/package.json", `{ "name": "dep", "type": "module", "main": "index.js" }\n`);
  write("prototype/node_modules/dep/index.js", `export const name = "prototype-dep";\n`);
});
afterAll(() => rmSync(dir, { recursive: true, force: true }));

async function bundle(): Promise<string> {
  const result = (await build({
    configFile: false,
    logLevel: "silent",
    root: path.join(dir, "prototype"),
    plugins: [prototypeOverlay({ own: own(), base: base() })],
    build: { write: false, minify: false, modulePreload: false, rollupOptions: { input: path.join(own(), "main.tsx") } },
  })) as Rolldown.RolldownOutput;
  return result.output.map((o) => (o.type === "chunk" ? o.code : "")).join("\n");
}

describe("the overlay", () => {
  it("lays the prototype's files over the app's", async () => {
    const code = await bundle();
    // `@/a` and the relative `./b` come from the prototype, `@/c` from the app.
    expect(code).toContain("prototype-a");
    expect(code).not.toContain("app-a");
    expect(code).toContain("prototype-b");
    expect(code).not.toContain("app-b");
    expect(code).toContain("app-c");
    expect(code).toContain("prototype-dep");
  });

  it("tells Tailwind to read both source folders and the kits", () => {
    const transform = prototypeOverlay({ own: own(), base: base() }).transform as (code: string, id: string) => { code: string } | null;
    const css = transform(`@import "tailwindcss";`, `${base()}/styles/globals.css`);
    expect(css?.code).toContain(`@source "..";`);
    expect(css?.code).toContain(`@source "../../../prototype/src";`);
    // The kits' folder and their default sizes.
    expect(css?.code).toMatch(/@source "[^"]*src";\s+@layer base/);
    expect(css?.code).toContain("--control-h");
    expect(css?.code).not.toContain(`@source ".";`);
    expect(transform(`.a {}`,`${base()}/styles/other.css`)).toBeNull();
  });
});
