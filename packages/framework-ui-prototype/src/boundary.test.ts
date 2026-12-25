import { readdirSync, readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

// The package is every product's: nothing of the product it was taken from may be in it, and no port of anyone.
const root = path.resolve(import.meta.dirname, "..");
const files = ["src", "cli"]
  .flatMap((folder) => readdirSync(path.join(root, folder), { recursive: true, encoding: "utf8" }).map((f) => path.join(folder, f)))
  .filter((f) => /\.(ts|tsx|mjs|mts|css)$/.test(f) && !/\.test\.tsx?$/.test(f));

describe("the package's boundary", () => {
  it.each(files)("%s has nothing of one product", (file) => {
    const text = readFileSync(path.join(root, file), "utf8");
    expect(text).not.toMatch(/construction|kranjc|gradnje/i);
    expect(text).not.toMatch(/localhost:\d/);
  });

  it("looks at the sources", () => {
    expect(files).toContain(path.join("cli", "create.mjs"));
  });
});
