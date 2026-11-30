#!/usr/bin/env node
// framework-ui-check-i18n <locales folder> [--eager common,auth] [--max-keys 300] [--max-eager-kb 24]
// Checks an app's translation catalogs (<folder>/<language>/<namespace>.json): every language has every
// en-US namespace with the same keys and placeholders, no file is too big, and the first screen's en-US
// namespaces stay within their budget. Prints one line per problem and exits 1 when there is any.
import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";

let checker;
try {
  checker = await import("../dist/i18n/checkCatalogs.js");
} catch {
  console.error("framework-ui-check-i18n: the package isn't built. In a clone of tl-framework, run npm run build first.");
  process.exit(2);
}
const { checkCatalogs } = checker;

const args = process.argv.slice(2);
const folder = args.find((a, i) => !a.startsWith("--") && !args[i - 1]?.startsWith("--"));
const option = (name) => {
  const i = args.indexOf(name);
  return i >= 0 ? args[i + 1] : undefined;
};
if (!folder || !existsSync(folder) || !statSync(folder).isDirectory()) {
  console.error("usage: framework-ui-check-i18n <locales folder> [--eager common,auth] [--max-keys 300] [--max-eager-kb 24]");
  process.exit(2);
}

const files = [];
for (const language of readdirSync(folder, { withFileTypes: true })) {
  if (!language.isDirectory()) continue;
  for (const entry of readdirSync(join(folder, language.name))) {
    if (!entry.endsWith(".json")) continue;
    const text = readFileSync(join(folder, language.name, entry));
    let catalog;
    try {
      catalog = JSON.parse(text.toString("utf8").replace(/^﻿/, ""));
    } catch (error) {
      console.error(`${language.name}/${entry}: not valid JSON (${error.message})`);
      process.exit(1);
    }
    files.push({ language: language.name, namespace: entry.slice(0, -".json".length), catalog, bytes: text.byteLength });
  }
}

const limits = {};
if (option("--eager")) limits.eager = option("--eager").split(",").map((s) => s.trim()).filter(Boolean);
const number = (name) => {
  const value = Number(option(name));
  if (!Number.isFinite(value) || value <= 0) {
    console.error(`framework-ui-check-i18n: ${name} needs a positive number, not ${option(name)}`);
    process.exit(2);
  }
  return value;
};
if (option("--max-keys") !== undefined) limits.maxKeysPerFile = number("--max-keys");
if (option("--max-eager-kb") !== undefined) limits.maxEagerBytes = number("--max-eager-kb") * 1024;

const problems = checkCatalogs(files, limits);
for (const problem of problems) console.error(problem);
if (problems.length > 0) {
  console.error(`framework-ui-check-i18n: ${problems.length} problem(s) in ${folder}.`);
  process.exit(1);
}
console.log(`framework-ui-check-i18n: ${files.length} catalog files in ${folder} are complete and within their limits.`);
