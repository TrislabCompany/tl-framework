/// <reference types="node" />
import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { PARTIES_NAMESPACES, partiesTranslations } from "./i18n";
import { PARTIES_ROUTES } from "./routes";

describe("the route list", () => {
  it("names each route once, with a path of its own", () => {
    expect(new Set(PARTIES_ROUTES.map((r) => r.id)).size).toBe(PARTIES_ROUTES.length);
    expect(new Set(PARTIES_ROUTES.map((r) => r.path)).size).toBe(PARTIES_ROUTES.length);
    for (const route of PARTIES_ROUTES) expect(route.path).not.toMatch(/^\//);
  });

  it("gates every page with a permission the server registers", () => {
    for (const route of PARTIES_ROUTES) expect(route.permission).toBe("Permissions.Parties.Parties.View");
  });

  it("uses only the module's namespaces", () => {
    for (const route of PARTIES_ROUTES) {
      for (const ns of route.namespaces) expect(PARTIES_NAMESPACES).toContain(ns);
    }
  });
});

describe("the translations", () => {
  it("have a loader for every namespace in every language", () => {
    for (const language of ["en-US", "sl-SI"] as const) {
      expect(Object.keys(partiesTranslations[language]).sort()).toEqual([...PARTIES_NAMESPACES].sort());
    }
  });

  it("have the same keys in Slovenian as in English", () => {
    for (const ns of PARTIES_NAMESPACES) {
      const read = (language: string) => Object.keys(JSON.parse(readFileSync(`src/locales/${language}/${ns}.json`, "utf8"))).sort();
      expect(read("sl-SI"), ns).toEqual(read("en-US"));
    }
  });
});
