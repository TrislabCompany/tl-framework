/// <reference types="node" />
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";

// The package's boundary (architecture.md, "The client side of a module"): what it may import, and
// that it never touches a token. A product's own lint can't see inside the package, so this test does.
const ALLOWED = [
  "@trislabcompany/framework-ui",
  "react",
  "react/jsx-runtime",
  "react-dom",
  "react-i18next",
  "i18next",
  "react-router",
  "@tanstack/react-query",
  "lucide-react",
  "qrcode",
];
const TEST_ONLY = ["vitest", "vitest/browser", "vitest-browser-react", "axe-core", "node:fs", "node:path"];

function sources(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) return sources(path);
    return /\.(ts|tsx)$/.test(name) ? [path] : [];
  });
}

const FILES = sources("src").map((path) => ({ path: relative("src", path).replaceAll("\\", "/"), text: readFileSync(path, "utf8") }));
const isTest = (path: string) => /\.test\.tsx?$/.test(path) || path.startsWith("testing/");

function imports(text: string): string[] {
  const found = [...text.matchAll(/(?:import|export)\s[^;]*?from\s+"([^"]+)"|import\("([^"]+)"\)|^import\s+"([^"]+)"/gm)];
  return found.map((m) => m[1] ?? m[2] ?? m[3]);
}

describe("the package's boundary", () => {
  it("imports only framework-ui's index, its peers and its own files", () => {
    const wrong: string[] = [];
    for (const file of FILES.filter((f) => f.path !== "boundary.test.ts")) {
      for (const specifier of imports(file.text)) {
        if (specifier.startsWith(".")) continue;
        if (ALLOWED.includes(specifier)) continue;
        if (isTest(file.path) && TEST_ONLY.includes(specifier)) continue;
        if (isTest(file.path) && specifier.startsWith("@trislabcompany/framework-ui/") && specifier.endsWith(".css")) continue;
        wrong.push(`${file.path}: ${specifier}`);
      }
    }
    expect(wrong).toEqual([]);
  });

  it("never reads, stores or sends a token", () => {
    const wrong = FILES.filter((file) => !isTest(file.path))
      .filter((file) => /localStorage|sessionStorage|["']Authorization["']|Bearer |accessToken|refreshToken/.test(file.text))
      .map((file) => file.path);
    expect(wrong).toEqual([]);
  });

  it("finds the imports of a file", () => {
    expect(imports('import { a } from "x";\nimport "y.css";\nconst p = import("./z");')).toEqual(["x", "y.css", "./z"]);
  });
});
