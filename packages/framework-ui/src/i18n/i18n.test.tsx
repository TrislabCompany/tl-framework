import { renderToStaticMarkup } from "react-dom/server";
import { I18nextProvider } from "react-i18next";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { checkCatalogs } from "./checkCatalogs";
import { createFrameworkI18n, namespacesFromGlob } from "./createI18n";
import { formatDate, formatMoney, formatNumber } from "./format";
import { LanguageSwitch } from "./LanguageSwitch";
import { fallbackChain, missingKeyFallback, toCanonical } from "./languages";

describe("languages", () => {
  it("maps variants onto the supported tags", () => {
    expect(toCanonical("sl")).toBe("sl-SI");
    expect(toCanonical("en-GB")).toBe("en-US");
    expect(toCanonical("sl-SI")).toBe("sl-SI");
    expect(toCanonical("de-DE")).toBe("de-DE");
  });

  it("always ends the fallback chain in en-US", () => {
    expect(fallbackChain("sl-SI")).toEqual(["sl-SI", "en-US"]);
    expect(fallbackChain("en-US")).toBe("en-US");
    expect(fallbackChain("de-DE")).toBe("en-US");
  });

  it("renders the caller's default, or the key's last segment", () => {
    expect(missingKeyFallback("status.invoiced", "Invoiced")).toBe("Invoiced");
    expect(missingKeyFallback("status.invoiced")).toBe("Invoiced");
  });
});

describe("format", () => {
  it("formats by language", () => {
    // Slovenian groups thousands from five digits on (CLDR), so 12345.5, not 1234.5.
    expect(formatNumber(12345.5, "sl-SI")).toBe("12.345,5");
    expect(formatNumber(12345.5, "en-US")).toBe("12,345.5");
    expect(formatMoney(12345.5, "EUR", "sl-SI")).toBe("12.345,50\u00a0€");
    // Explicit fields, not dateStyle "short": its year has two or four digits depending on the ICU version.
    expect(formatDate("2026-11-23T12:00:00Z", "sl-SI", { day: "numeric", month: "numeric", year: "numeric", timeZone: "UTC" })).toBe("23. 11. 2026");
  });
});

describe("createFrameworkI18n", () => {
  // The detector reads the browser's language; pin it so the machine running the tests doesn't decide.
  beforeEach(() => {
    vi.stubGlobal("navigator", { language: "en-US", languages: ["en-US"] });
  });
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  const slovenian = {
    common: vi.fn(async () => ({ default: { hello: "Pozdravljeni", nested: { save: "Shrani" } } })),
    billing: vi.fn(async () => ({ default: { invoice: "Račun" } })),
  };

  const setup = (overrides?: Parameters<typeof createFrameworkI18n>[0]["overrides"]) => {
    slovenian.common.mockClear();
    slovenian.billing.mockClear();
    return createFrameworkI18n<"billing">({
      storageKey: "test.app",
      eager: { common: { hello: "Hello", nested: { save: "Save" } } },
      lazy: { billing: async () => ({ default: { invoice: "Invoice" } }) },
      languages: { "sl-SI": slovenian },
      overrides,
    });
  };

  it("loads a language before switching to it, and falls back to en-US", async () => {
    const app = setup();
    await app.init("en-US");
    expect(app.i18n.t("hello")).toBe("Hello");

    expect(await app.changeLanguage("sl-SI")).toBe(true);
    expect(app.i18n.t("nested.save")).toBe("Shrani");
    expect(app.i18n.t("missing.key", { defaultValue: "Fallback" })).toBe("Fallback");
  });

  it("loads only the namespaces in use, in the language on screen, when a route needs them", async () => {
    const app = setup();
    await app.init("en-US");
    await app.changeLanguage("sl-SI");
    expect(slovenian.common).toHaveBeenCalledTimes(1);
    expect(slovenian.billing).not.toHaveBeenCalled();

    await app.loadNamespaces(["billing"]);
    expect(slovenian.billing).toHaveBeenCalledTimes(1);
    expect(app.i18n.t("billing:invoice")).toBe("Račun");

    // Loaded once: a second route with the same namespace, or a switch back, loads nothing again.
    await app.loadNamespaces(["billing"]);
    await app.changeLanguage("en-US");
    await app.changeLanguage("sl-SI");
    expect(slovenian.billing).toHaveBeenCalledTimes(1);
    expect(app.i18n.t("billing:invoice")).toBe("Račun");
  });

  it("loads a route opened during a language switch in the new language too", async () => {
    const app = setup();
    await app.init("en-US");
    const switching = app.changeLanguage("sl-SI");
    await app.loadNamespaces(["billing"]);
    await switching;
    expect(app.i18n.t("billing:invoice")).toBe("Račun");
  });

  it("loads route namespaces on demand in en-US", async () => {
    const app = setup();
    await app.init("en-US");
    await app.loadNamespaces(["billing"]);
    expect(app.i18n.t("billing:invoice")).toBe("Invoice");
  });

  it("keeps the language when its catalog fails to load", async () => {
    const app = createFrameworkI18n({
      storageKey: "test.failing",
      eager: { common: { hello: "Hello" } },
      languages: { "sl-SI": { common: () => Promise.reject(new Error("offline")) } },
    });
    await app.init("en-US");
    await expect(app.changeLanguage("sl-SI")).rejects.toThrow("offline");
    expect(app.i18n.language).toBe("en-US");
  });

  it("opens a route in English when the language's catalogs failed to load at start", async () => {
    vi.stubGlobal("navigator", { language: "sl-SI", languages: ["sl-SI"] });
    const failing = vi.fn(() => Promise.reject(new Error("offline")));
    const app = createFrameworkI18n<"billing">({
      storageKey: "test.failing-start",
      eager: { common: { hello: "Hello" } },
      lazy: { billing: async () => ({ default: { invoice: "Invoice" } }) },
      languages: { "sl-SI": { common: failing, billing: failing } },
    });
    await app.init("en-US");
    expect(app.i18n.resolvedLanguage).toBe("en-US");

    // The screen is English, so the route loads nothing in sl-SI and opens in English.
    await expect(app.loadNamespaces(["billing"])).resolves.toBeUndefined();
    expect(failing).toHaveBeenCalledTimes(1);
    expect(app.i18n.t("billing:invoice")).toBe("Invoice");
  });

  it("opens a route in English when its translation fails to load, and tries it again next time", async () => {
    const billing = vi
      .fn<() => Promise<{ default: Record<string, string> }>>()
      .mockRejectedValueOnce(new Error("offline"))
      .mockResolvedValue({ default: { invoice: "Račun" } });
    const app = createFrameworkI18n<"billing">({
      storageKey: "test.failing-route",
      eager: { common: { hello: "Hello" } },
      lazy: { billing: async () => ({ default: { invoice: "Invoice" } }) },
      languages: {
        "sl-SI": {
          common: async () => ({ default: { hello: "Pozdravljeni" } }),
          billing,
        },
      },
    });
    await app.init("en-US");
    expect(await app.changeLanguage("sl-SI")).toBe(true);

    await expect(app.loadNamespaces(["billing"])).resolves.toBeUndefined();
    expect(app.i18n.t("billing:invoice")).toBe("Invoice");
    expect(app.i18n.t("hello")).toBe("Pozdravljeni");

    await app.loadNamespaces(["billing"]);
    expect(billing).toHaveBeenCalledTimes(2);
    expect(app.i18n.t("billing:invoice")).toBe("Račun");
  });

  it("fails the route when its en-US catalog fails to load", async () => {
    const app = createFrameworkI18n<"billing">({
      storageKey: "test.failing-english",
      eager: { common: { hello: "Hello" } },
      lazy: { billing: () => Promise.reject(new Error("offline")) },
    });
    await app.init("en-US");
    await expect(app.loadNamespaces(["billing"])).rejects.toThrow("offline");
  });

  it("applies the product's overrides over each namespace, asking the browser to revalidate them", async () => {
    const fetch = vi.fn(async (input: RequestInfo | URL) => {
      const body = String(input).includes("lng=sl-SI&ns=app.common") ? { "nested.save": "Shrani spremembe" } : {};
      return new Response(JSON.stringify(body), { status: 200 });
    });
    const app = setup({ url: "/api/v1/translations/overrides", namespace: (ns) => `app.${ns}`, fetch });
    await app.init("en-US");
    await app.changeLanguage("sl-SI");

    expect(app.i18n.t("nested.save")).toBe("Shrani spremembe");
    expect(app.i18n.t("hello")).toBe("Pozdravljeni");
    expect(fetch).toHaveBeenCalledWith(
      "/api/v1/translations/overrides?lng=sl-SI&ns=app.common",
      expect.objectContaining({ cache: "no-cache", credentials: "omit" }),
    );
  });

  it("shows the catalog's own texts when the overrides can't be read", async () => {
    const fetch = vi.fn(async () => {
      throw new Error("offline");
    });
    const app = setup({ url: "/api/v1/translations/overrides", fetch });
    await app.init("en-US");

    expect(await app.changeLanguage("sl-SI")).toBe(true);
    expect(app.i18n.t("nested.save")).toBe("Shrani");
  });

  it("names a namespace by its file in an import.meta.glob", () => {
    const load = async () => ({ default: {} });
    expect(Object.keys(namespacesFromGlob({ "./sl-SI/settings.json": load, "/src/locales/sl-SI/common.json": load }))).toEqual([
      "settings",
      "common",
    ]);
  });
});

describe("checkCatalogs", () => {
  const file = (language: string, namespace: string, catalog: Record<string, unknown>, bytes = 10) => ({
    language,
    namespace,
    catalog: catalog as never,
    bytes,
  });

  it("accepts complete catalogs whose plural forms differ by language", () => {
    expect(
      checkCatalogs([
        file("en-US", "common", { items_one: "{{count}} item", items_other: "{{count}} items", title: "Hi {{name}}" }),
        file("sl-SI", "common", {
          items_one: "{{count}} element",
          items_two: "{{count}} elementa",
          items_few: "{{count}} elementi",
          items_other: "{{count}} elementov",
          title: "Živjo {{name}}",
        }),
      ]),
    ).toEqual([]);
  });

  it("reports a missing namespace or key, an orphan key and a changed placeholder", () => {
    const problems = checkCatalogs([
      file("en-US", "common", { a: "A", b: { c: "Hi {{name}}" } }),
      file("en-US", "settings", { x: "X" }),
      file("sl-SI", "common", { b: { c: "Živjo {{user}}" }, d: "D" }),
    ]);
    expect(problems).toEqual([
      "sl-SI/common.json: missing key a",
      "sl-SI/common.json: b.c uses {{user}} but en-US uses {{name}}",
      "sl-SI/common.json: key d is not in en-US",
      "sl-SI/settings.json: missing",
    ]);
  });

  it("reports a file with too many keys and a first screen over its budget", () => {
    const many = Object.fromEntries(Array.from({ length: 4 }, (_, i) => [`k${i}`, "v"]));
    const problems = checkCatalogs([file("en-US", "common", many, 2000), file("en-US", "auth", { a: "A" }, 1000)], {
      maxKeysPerFile: 3,
      eager: ["common", "auth"],
      maxEagerBytes: 2500,
    });
    expect(problems).toEqual([
      "en-US/common.json: 4 keys, more than 3; split it by feature",
      "the first screen's texts (common, auth) weigh 3000 bytes, more than 2500; move a namespace a route needs to lazy",
    ]);
  });
});

describe("LanguageSwitch", () => {
  beforeEach(() => {
    vi.stubGlobal("navigator", { language: "en-US", languages: ["en-US"] });
  });

  it("offers every language in its own words", async () => {
    const app = createFrameworkI18n({ storageKey: "test.switch", eager: { common: {} } });
    await app.init("en-US");
    const html = renderToStaticMarkup(
      <I18nextProvider i18n={app.i18n}>
        <LanguageSwitch changeLanguage={app.changeLanguage} />
      </I18nextProvider>,
    );
    expect(html).toContain("English");
    expect(html).toContain("Slovenščina");
    expect(html).toContain('lang="sl-SI"');
  });
});
