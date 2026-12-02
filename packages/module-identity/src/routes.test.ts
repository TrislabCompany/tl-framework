/// <reference types="node" />
import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { IDENTITY_NAMESPACES, identityTranslations } from "./i18n";
import { IDENTITY_ROUTES } from "./routes";

describe("the route list", () => {
  it("names each route once, with a path of its own", () => {
    expect(new Set(IDENTITY_ROUTES.map((r) => r.id)).size).toBe(IDENTITY_ROUTES.length);
    expect(new Set(IDENTITY_ROUTES.map((r) => r.path)).size).toBe(IDENTITY_ROUTES.length);
    for (const route of IDENTITY_ROUTES) expect(route.path).not.toMatch(/^\//);
  });

  it("gates every page but the account's security and the invitation link", () => {
    const open = IDENTITY_ROUTES.filter((r) => !r.permission).map((r) => r.id);
    expect(open).toEqual(["security", "acceptInvitation"]);
    expect(IDENTITY_ROUTES.filter((r) => r.public).map((r) => r.id)).toEqual(["acceptInvitation"]);
    for (const route of IDENTITY_ROUTES) {
      if (route.permission) expect(route.permission).toMatch(/^Permissions\.[A-Za-z]+\.[A-Za-z]+$/);
    }
  });

  it("uses only the module's namespaces", () => {
    for (const route of IDENTITY_ROUTES) {
      for (const ns of route.namespaces) expect(IDENTITY_NAMESPACES).toContain(ns);
    }
  });
});

describe("the translations", () => {
  it("have a loader for every namespace in every language", () => {
    for (const language of ["en-US", "sl-SI"] as const) {
      expect(Object.keys(identityTranslations[language]).sort()).toEqual([...IDENTITY_NAMESPACES].sort());
    }
  });

  // Slovenian has more plural forms (_two, _few) than English, so the forms fold into one key.
  it("have the same keys in Slovenian as in English", () => {
    const keys = (value: unknown, prefix = ""): string[] =>
      typeof value === "object" && value !== null
        ? Object.entries(value).flatMap(([k, v]) => keys(v, prefix ? `${prefix}.${k}` : k))
        : [prefix.replace(/_(zero|one|two|few|many|other)$/, "")];
    for (const ns of IDENTITY_NAMESPACES) {
      const read = (language: string) => JSON.parse(readFileSync(`src/locales/${language}/${ns}.json`, "utf8"));
      expect([...new Set(keys(read("sl-SI")))].sort(), ns).toEqual([...new Set(keys(read("en-US")))].sort());
    }
  });
});
