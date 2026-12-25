import { existsSync, readdirSync, readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

// Keeps ../INDEX.md, the map of the framework's UI that products link to, in step with the packages. The modules are
// named by their entry points only, as a change to a module does not run this package's tests.
const packages = fileURLToPath(new URL("../../", import.meta.url));
const index = readFileSync(`${packages}framework-ui-prototype/INDEX.md`, "utf8");
const named = new Set([...index.matchAll(/`((?:framework|module)-[a-z-]+\/src\/[^`\s]+)`/g)].map((match) => match[1]!));

// Parts a product never imports by itself: a component's internals, the language rules' check and the test helpers.
const INTERNAL = /(\.test\.|\.d\.ts$|\/testing\/|\/locales\/|^framework-ui\/src\/(index\.ts|i18n\/checkCatalogs\.ts|theme\/rawColors\.ts)$|^framework-ui-prototype\/src\/index\.ts$)/;

const sources = (name: string) =>
  (readdirSync(`${packages}${name}/src`, { recursive: true }) as string[])
    .map((file) => `${name}/src/${file.replaceAll("\\", "/")}`)
    .filter((file) => /\.(tsx?|css)$/.test(file) && !INTERNAL.test(file));

describe("the index of the framework's UI", () => {
  it("names every source file a product can use", () => {
    expect([...sources("framework-ui"), ...sources("framework-ui-prototype")].filter((file) => !named.has(file))).toEqual([]);
  });

  it("names no file that is gone", () => {
    expect([...named].filter((file) => !existsSync(`${packages}${file}`))).toEqual([]);
  });
});
