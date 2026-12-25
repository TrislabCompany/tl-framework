import { existsSync, readFileSync } from "node:fs";
import path from "node:path";
import type { PluginOption, UserConfig } from "vite";
import { prototypeOverlay } from "./overlay.js";

export interface PrototypeConfigOptions {
  command: "serve" | "build";
  /** The prototype's folder (`import.meta.dirname`). */
  root: string;
  /** The app underneath, from the prototype's folder: "../dashboard", "../../web". */
  base: string;
  /** The app's name: `admin` takes the port `admin_prototype`, every other `app_prototype`. */
  app: string;
  /** The app's own plugins: React, Tailwind. */
  plugins?: PluginOption[];
}

/** The port of a prototype, from the product's ports.json (docs/local-ports.md). */
export function prototypePort(portsFile: string, app: string): number {
  const name = app === "admin" ? "admin_prototype" : "app_prototype";
  if (!existsSync(portsFile)) throw new Error(`No ${portsFile}: a prototype takes its port "${name}" from the product's ports.json.`);
  const ports = (JSON.parse(readFileSync(portsFile, "utf8")) as { block?: number; ports?: Record<string, number> }).ports;
  const port = ports?.[name];
  if (!Number.isInteger(port)) {
    throw new Error(`${portsFile} has no port "${name}". Add it to ports.json: its position in the product's block is ${app === "admin" ? 27 : 26}.`);
  }
  return port as number;
}

export function prototypeConfig({ command, root, base, app, plugins = [] }: PrototypeConfigOptions): UserConfig {
  const baseDir = path.resolve(root, base);
  const own = path.join(root, "src");
  const pkg = JSON.parse(readFileSync(path.join(root, "package.json"), "utf8")) as { dependencies?: Record<string, string> };
  // Only the dev and preview servers need the port.
  const port = command === "serve" ? prototypePort(path.resolve(root, "../../ports.json"), app) : undefined;
  const publicDir = existsSync(path.join(root, "public")) ? path.join(root, "public") : path.join(baseDir, "public");

  return {
    root,
    publicDir,
    plugins: [prototypeOverlay({ own, base: path.join(baseDir, "src") }), ...plugins],
    resolve: {
      // An app file's packages come from the prototype's node_modules, so there is one copy of React.
      dedupe: Object.keys(pkg.dependencies ?? {}),
    },
    build: { chunkSizeWarningLimit: 1500 },
    optimizeDeps: {
      entries: ["index.html", "src/**/*.{ts,tsx}", `${path.relative(root, baseDir).split(path.sep).join("/")}/src/**/*.{ts,tsx}`, "!**/*.{test,spec}.{ts,tsx}"],
    },
    // The dev server and the preview never run together, so they share the prototype's one port.
    preview: { port, strictPort: true },
    server: {
      port,
      strictPort: true,
      // The product's root: the app underneath and the prototype are both under it.
      fs: { allow: [path.resolve(root, "../..")] },
    },
  };
}
