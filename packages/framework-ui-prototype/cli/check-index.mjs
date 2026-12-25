#!/usr/bin/env node
// Keeps a prototype's INDEX.md, the map agents read before they search, in step with its files: every source and test
// file under src/ and tests/ is named in it, and every `src/...` or `tests/...` path it names exists. Descriptions are
// not checked.
//
//   framework-ui-prototype-check-index [<prototype folder>]
import { existsSync, readdirSync, readFileSync, realpathSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

// Every source file (code or stylesheet), and every test; a test's helpers need no line.
const SOURCE = /^(src\/.*\.(tsx?|css)|tests\/.*\.(spec|test)\.tsx?)$/;

const filesUnder = (root, folder) =>
  existsSync(path.join(root, folder))
    ? readdirSync(path.join(root, folder), { withFileTypes: true }).flatMap((entry) => {
        const file = `${folder}/${entry.name}`;
        if (entry.isDirectory()) return entry.name === "node_modules" ? [] : filesUnder(root, file);
        return SOURCE.test(file) && !file.endsWith(".d.ts") ? [file] : [];
      })
    : [];

/** The files INDEX.md does not name, and the paths it names that are gone. Throws when there is no INDEX.md. */
export function checkIndex(dir = ".") {
  const root = path.resolve(dir);
  const index = path.join(root, "INDEX.md");
  if (!existsSync(index)) throw new Error(`No INDEX.md in ${root}.`);
  const files = [...filesUnder(root, "src"), ...filesUnder(root, "tests")].sort();
  // A path with a placeholder (`<module>`) or a wildcard is a pattern, not a file.
  const named = new Set([...readFileSync(index, "utf8").matchAll(/`((?:src|tests)\/[^`\s<*]*)`/g)].map((match) => match[1]));
  return {
    files: files.length,
    missing: files.filter((file) => !named.has(file)),
    stale: [...named].filter((file) => !existsSync(path.join(root, file))),
  };
}

export function main(argv) {
  try {
    const { files, missing, stale } = checkIndex(argv[0]);
    for (const file of missing) console.log(`not in INDEX.md: ${file}`);
    for (const file of stale) console.log(`in INDEX.md but gone: ${file}`);
    console.log(`prototype index: ${files} files, ${missing.length} missing, ${stale.length} stale`);
    return missing.length || stale.length ? 1 : 0;
  } catch (error) {
    console.error(error.message);
    return 1;
  }
}

// npm runs a bin through a link, so compare the real paths.
if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = main(process.argv.slice(2));
