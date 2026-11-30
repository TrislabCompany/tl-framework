// ".js": the CLI (framework-ui-check-i18n) imports this module in plain Node, which needs the extension.
import { DEFAULT_LANGUAGE } from "./languages.js";
import type { Catalog } from "./createI18n";

/** The limits `framework-ui-check-i18n` holds an app's catalogs to. */
export interface CatalogLimits {
  /** The most keys one namespace file may hold; a bigger one is split by feature. Default 300. */
  maxKeysPerFile: number;
  /** The en-US namespaces the first screen loads with the app shell. */
  eager: readonly string[];
  /** The most bytes those eager en-US files may weigh together. Default 24 KiB. */
  maxEagerBytes: number;
}

export const DEFAULT_CATALOG_LIMITS: CatalogLimits = { maxKeysPerFile: 300, eager: [], maxEagerBytes: 24 * 1024 };

/** One namespace file as read from disk: its language, namespace, parsed content and size in bytes. */
export interface CatalogFile {
  language: string;
  namespace: string;
  catalog: Catalog;
  bytes: number;
}

const PLURAL = /_(zero|one|two|few|many|other)$/;
const PLACEHOLDER = /\{\{\s*([^}\s,]+)[^}]*\}\}/g;

/** Every text of a catalog by its flat key (`nested.save`). */
export function flatten(catalog: Catalog, prefix = ""): Map<string, string> {
  const entries = new Map<string, string>();
  for (const [key, value] of Object.entries(catalog)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (typeof value === "string") entries.set(path, value);
    else for (const [inner, text] of flatten(value, path)) entries.set(inner, text);
  }
  return entries;
}

/**
 * The keys of a language with their plural forms folded into one: Slovenian has `_one`, `_two`,
 * `_few` and `_other` where English has `_one` and `_other`, and both are complete. The value is
 * the set of `{{placeholders}}` the forms use together.
 */
function byBaseKey(catalog: Catalog): Map<string, Set<string>> {
  const keys = new Map<string, Set<string>>();
  for (const [key, text] of flatten(catalog)) {
    const base = key.replace(PLURAL, "");
    const placeholders = keys.get(base) ?? new Set<string>();
    for (const match of text.matchAll(PLACEHOLDER)) {
      if (match[1] !== "count") placeholders.add(match[1]!);
    }
    keys.set(base, placeholders);
  }
  return keys;
}

/**
 * Checks an app's catalogs and returns one line per problem:
 * - every namespace of en-US exists in every other language, with the same keys (plural forms
 *   folded) and the same placeholders, and no language has a namespace or key en-US lacks;
 * - no file holds more than `maxKeysPerFile` keys;
 * - the eager en-US namespaces weigh no more than `maxEagerBytes` together.
 */
export function checkCatalogs(files: readonly CatalogFile[], limits: Partial<CatalogLimits> = {}): string[] {
  const { maxKeysPerFile, eager, maxEagerBytes } = { ...DEFAULT_CATALOG_LIMITS, ...limits };
  const problems: string[] = [];
  const english = new Map(files.filter((f) => f.language === DEFAULT_LANGUAGE).map((f) => [f.namespace, f]));
  if (english.size === 0) return [`no ${DEFAULT_LANGUAGE} catalogs found`];

  const languages = [...new Set(files.map((f) => f.language))].filter((l) => l !== DEFAULT_LANGUAGE).sort();
  for (const language of languages) {
    const own = new Map(files.filter((f) => f.language === language).map((f) => [f.namespace, f]));
    for (const namespace of own.keys()) {
      if (!english.has(namespace)) problems.push(`${language}/${namespace}.json: no ${DEFAULT_LANGUAGE}/${namespace}.json`);
    }
    for (const [namespace, source] of english) {
      const translated = own.get(namespace);
      if (!translated) {
        problems.push(`${language}/${namespace}.json: missing`);
        continue;
      }
      const expected = byBaseKey(source.catalog);
      const actual = byBaseKey(translated.catalog);
      for (const [key, placeholders] of expected) {
        const found = actual.get(key);
        if (!found) {
          problems.push(`${language}/${namespace}.json: missing key ${key}`);
        } else if ([...placeholders].sort().join() !== [...found].sort().join()) {
          problems.push(
            `${language}/${namespace}.json: ${key} uses {{${[...found].sort().join("}}, {{")}}} but ${DEFAULT_LANGUAGE} uses {{${[...placeholders].sort().join("}}, {{")}}}`,
          );
        }
      }
      for (const key of actual.keys()) {
        if (!expected.has(key)) problems.push(`${language}/${namespace}.json: key ${key} is not in ${DEFAULT_LANGUAGE}`);
      }
    }
  }

  for (const file of files) {
    const count = flatten(file.catalog).size;
    if (count > maxKeysPerFile) {
      problems.push(`${file.language}/${file.namespace}.json: ${count} keys, more than ${maxKeysPerFile}; split it by feature`);
    }
  }

  let eagerBytes = 0;
  for (const namespace of eager) {
    const file = english.get(namespace);
    if (!file) problems.push(`eager namespace ${namespace}: no ${DEFAULT_LANGUAGE}/${namespace}.json`);
    else eagerBytes += file.bytes;
  }
  if (eagerBytes > maxEagerBytes) {
    problems.push(
      `the first screen's texts (${eager.join(", ")}) weigh ${eagerBytes} bytes, more than ${maxEagerBytes}; move a namespace a route needs to lazy`,
    );
  }

  return problems;
}
