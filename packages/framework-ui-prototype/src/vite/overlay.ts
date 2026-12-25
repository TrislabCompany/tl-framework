// A prototype is the real app with a few files laid over it: an import of `@/x` resolves to the prototype's src/x when
// it exists, else to the app's. A relative import inside an app file that lands on a file the prototype also has gets
// the prototype's. So everything the prototype does not draw itself is the app's own, and it follows the app.
import { existsSync, readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { normalizePath, type Plugin } from "vite";

export interface OverlayOptions {
  /** The prototype's source folder (absolute). */
  own: string;
  /** The source folder of the app underneath (absolute). */
  base: string;
}

export function prototypeOverlay(options: OverlayOptions): Plugin {
  // Vite's ids use forward slashes, on Windows too.
  const own = normalizePath(path.resolve(options.own));
  const base = normalizePath(path.resolve(options.base));
  // This package's dist (its src in this repository's tests).
  const kit = normalizePath(fileURLToPath(new URL("..", import.meta.url))).replace(/\/$/, "");

  /** The prototype's file over an app file, or null when it has none. */
  const shadow = (id: string): string | null => {
    const clean = id.split("?")[0] ?? id;
    if (!clean.startsWith(`${base}/`)) return null;
    const mine = own + clean.slice(base.length);
    return existsSync(mine) ? mine + id.slice(clean.length) : null;
  };

  return {
    name: "tl-prototype-overlay",
    enforce: "pre",
    async resolveId(source, importer, resolveOptions) {
      const opts = { ...resolveOptions, skipSelf: true };
      if (source.startsWith("@/")) {
        const rel = source.slice(2);
        const mine = await this.resolve(`${own}/${rel}`, importer, opts);
        if (mine) return mine;
        const found = await this.resolve(`${base}/${rel}`, importer, opts);
        if (!found) return null;
        const over = shadow(found.id);
        return over ? { ...found, id: over } : found;
      }
      if (!importer || !normalizePath(importer).startsWith(`${base}/`)) return null;
      // A package an app file imports (in its CSS too) comes from the prototype's node_modules, as if the prototype's
      // entry imported it: the app's own folder may have none, and there must be one copy of React.
      if (!source.startsWith(".") && !path.isAbsolute(source)) {
        return this.resolve(source, `${own}/main.tsx`, opts);
      }
      const found = await this.resolve(source, importer, opts);
      const over = found ? shadow(found.id) : null;
      return found && over ? { ...found, id: over } : null;
    },
    transform(code, id) {
      // The app's folder is not under the prototype's root and the kits are in this package, so Tailwind is told to
      // read them for their classes; the kits' default sizes (styles.css) come with it.
      const file = id.split("?")[0] ?? id;
      if (!file.endsWith(".css") || !/@import\s+["']tailwindcss["']/.test(code)) return null;
      const from = path.posix.dirname(file);
      const source = (dir: string) => `@source "${path.posix.relative(from, dir) || "."}";`;
      const styles = readFileSync(`${kit}/styles.css`, "utf8").replace(`@source ".";`, source(kit));
      return { code: `${code}\n${source(base)}\n${source(own)}\n${styles}`, map: null };
    },
  };
}
