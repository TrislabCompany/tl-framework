// Test-only helpers of the browser tests: not built into dist (tsconfig.build.json).
import axe from "axe-core";
import { createFrameworkI18n } from "../i18n/createI18n";
import { applyColorScheme } from "../theme/colorScheme";
import "../theme/theme.css";
import "../theme/fonts.css";

export const SCHEMES = ["light", "dark"] as const;

/** Puts the page in light or dark, as an app does, and waits for Inter. */
export async function useScheme(scheme: (typeof SCHEMES)[number]): Promise<void> {
  applyColorScheme(scheme);
  await document.fonts.ready;
}

/**
 * Waits until Inter is loaded for the text on the page. A browser loads a font only when text first
 * needs it, and Inter is split into unicode-range subsets, so `document.fonts.ready` in useScheme
 * resolves at once, before anything is rendered. Call this after render, with the rendered element,
 * or a screenshot can be taken in the fallback font. Throws if Inter is not declared.
 */
export async function interLoaded(element: Element): Promise<void> {
  const faces = await document.fonts.load('1em "Inter Variable"', element.textContent ?? "");
  if (faces.length === 0) throw new Error('Inter Variable is not declared or not loaded');
  await document.fonts.ready;
}

const LANGUAGE_STORAGE_KEY = "framework-ui.browser-test";

/**
 * An English i18n instance, as an app starts it. The language detector caches the choice in
 * localStorage under `<storageKey>.lng`, which every test file of a browser session shares, so it is
 * cleared here (a test that switched to Slovenian must not leave it to the next one) and English
 * is pinned.
 */
export async function englishI18n() {
  localStorage.removeItem(`${LANGUAGE_STORAGE_KEY}.lng`);
  const app = createFrameworkI18n({ storageKey: LANGUAGE_STORAGE_KEY, eager: { common: {} } });
  await app.init("en-US");
  await app.changeLanguage("en-US");
  return app;
}

/** The WCAG 2.2 A and AA violations axe finds in the element, as "rule: help (targets)" lines. */
export async function accessibilityViolations(element: Element): Promise<string[]> {
  const result = await axe.run(element, { runOnly: { type: "tag", values: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"] } });
  return result.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(" ")).join(", ")})`);
}
