import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { checkIndex, main } from "../cli/check-index.mjs";

let dir: string;
const write = (file: string, content = "export {};\n") => {
  mkdirSync(path.dirname(path.join(dir, file)), { recursive: true });
  writeFileSync(path.join(dir, file), content);
};

beforeEach(() => {
  dir = mkdtempSync(path.join(tmpdir(), "tl-index-"));
});
afterEach(() => rmSync(dir, { recursive: true, force: true }));

describe("checking a prototype's index", () => {
  it("passes when every file is named and every named path exists", () => {
    write("src/main.tsx");
    write("tests/a.spec.ts");
    write("src/env.d.ts");
    write("src/styles.css", "");
    write("INDEX.md", "`src/main.tsx`, `tests/a.spec.ts`, `src/styles.css`, `src/mocks/<module>.ts`, `../web/src/x.ts`\n");
    expect(checkIndex(dir)).toEqual({ files: 3, missing: [], stale: [] });
  });

  it("reports a file the index misses and a path that is gone", () => {
    write("src/pages/orders.tsx");
    write("INDEX.md", "`src/pages/old.tsx`\n");
    expect(checkIndex(dir)).toEqual({ files: 1, missing: ["src/pages/orders.tsx"], stale: ["src/pages/old.tsx"] });
  });

  it("counts a stylesheet as source, but not under tests", () => {
    write("src/styles/print.css", "");
    write("tests/fixture.css", "");
    write("INDEX.md", "");
    expect(checkIndex(dir)).toEqual({ files: 1, missing: ["src/styles/print.css"], stale: [] });
  });

  it("answers the command line with an exit code", () => {
    const log = vi.spyOn(console, "log").mockImplementation(() => {});
    const error = vi.spyOn(console, "error").mockImplementation(() => {});
    expect(main([dir])).toBe(1);
    expect(error).toHaveBeenCalledWith(expect.stringContaining("No INDEX.md"));
    write("INDEX.md", "");
    expect(main([dir])).toBe(0);
    write("src/a.ts");
    expect(main([dir])).toBe(1);
    expect(log).toHaveBeenCalledWith("not in INDEX.md: src/a.ts");
  });
});
