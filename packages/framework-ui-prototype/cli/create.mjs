#!/usr/bin/env node
// Creates clients/<app>-prototype in a product repository: the prototype over one of its apps.
//
//   framework-ui-prototype-create [--dir <product root>] [--base <app folder>] [--app <name>]
//
// --base is the app underneath: clients/dashboard (a SaaS product) or web (a webapp); found by itself when left out.
// --app names the prototype (default: the base's folder name). The port is read from the product's ports.json.
import { copyFileSync, existsSync, mkdirSync, readFileSync, realpathSync, writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { parseArgs } from "node:util";

const PACKAGE = "@trislabcompany/framework-ui-prototype";
const DEFAULT_BASES = ["clients/dashboard", "web"];
// What building the app needs; the base's own test and lint tools are not copied.
const DEV_DEPENDENCIES = ["@tailwindcss/vite", "@types/node", "@types/react", "@types/react-dom", "@vitejs/plugin-react", "tailwindcss", "typescript", "vite"];

const posix = (p) => p.split(path.sep).join("/");
const relative = (from, to) => {
  const found = posix(path.relative(from, to));
  return found.startsWith(".") ? found : `./${found}`;
};
const readJson = (file) => JSON.parse(readFileSync(file, "utf8"));

/** Creates the prototype and returns where it is and what to say about it. Throws before writing when it cannot. */
export function createPrototype({ dir = ".", base, app } = {}) {
  const root = path.resolve(dir);
  const found = base ?? DEFAULT_BASES.find((candidate) => existsSync(path.join(root, candidate, "package.json")));
  if (!found) throw new Error(`No app under ${root}: give --base (looked for ${DEFAULT_BASES.join(" and ")}).`);
  const baseDir = path.resolve(root, found);
  for (const needed of ["package.json", "index.html", "src/main.tsx"]) {
    if (!existsSync(path.join(baseDir, needed))) throw new Error(`${posix(path.join(found, needed))} is missing: --base must be a React app built with Vite.`);
  }
  const name = app ?? path.basename(baseDir);
  if (!/^[a-z0-9]+(-[a-z0-9]+)*$/.test(name)) throw new Error(`Not an app name: ${name} (lower case letters, digits, hyphens).`);
  const target = path.join(root, "clients", `${name}-prototype`);
  if (existsSync(target)) throw new Error(`${posix(path.relative(root, target))} exists already.`);

  const portName = name === "admin" ? "admin_prototype" : "app_prototype";
  const position = name === "admin" ? 27 : 26;
  const portsFile = path.join(root, "ports.json");
  if (!existsSync(portsFile)) throw new Error(`No ports.json in ${root}: a prototype takes its port "${portName}" from it.`);
  const ports = readJson(portsFile);
  const port = ports.ports?.[portName];
  if (!Number.isInteger(port)) {
    const example = Number.isInteger(ports.block) ? ` (block ${ports.block}: ${20000 + 100 * ports.block + position})` : "";
    throw new Error(`ports.json has no port "${portName}". Add it first: its position in the product's block is ${position}${example}.`);
  }

  const pkg = readJson(path.join(baseDir, "package.json"));
  const frameworkVersion = pkg.dependencies?.["@trislabcompany/framework-ui"];
  if (!frameworkVersion) throw new Error(`${posix(found)}/package.json does not depend on @trislabcompany/framework-ui.`);
  const ownVersion = readJson(fileURLToPath(new URL("../package.json", import.meta.url))).version;

  const dependencies = { ...pkg.dependencies, [PACKAGE]: frameworkVersion };
  // The kits import from "react-router"; an app on react-router-dom has it only underneath.
  if (!dependencies["react-router"] && dependencies["react-router-dom"]) dependencies["react-router"] = dependencies["react-router-dom"];
  const devDependencies = Object.fromEntries(DEV_DEPENDENCIES.filter((d) => pkg.devDependencies?.[d]).map((d) => [d, pkg.devDependencies[d]]));
  const sorted = (object) => Object.fromEntries(Object.entries(object).sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0)));

  const manifest = {
    name: `${(pkg.name ?? name).replace(/-(prototype|web|dashboard|admin)$/, "")}-${name}-prototype`,
    private: true,
    version: "0.0.0",
    type: "module",
    scripts: {
      dev: "vite",
      build: "vite build",
      preview: "vite preview",
      typecheck: "tsc -p tsconfig.json",
    },
    ...(pkg.packageManager ? { packageManager: pkg.packageManager } : {}),
    ...(pkg.engines ? { engines: pkg.engines } : {}),
    dependencies: sorted(dependencies),
    devDependencies: sorted(devDependencies),
    ...(pkg.overrides ? { overrides: pkg.overrides } : {}),
    ...(pkg.pnpm ? { pnpm: pkg.pnpm } : {}),
  };

  const baseFromTarget = relative(target, baseDir);
  const tsconfig = {
    compilerOptions: {
      target: "ES2022",
      lib: ["ES2023", "DOM", "DOM.Iterable"],
      module: "ESNext",
      moduleResolution: "bundler",
      allowImportingTsExtensions: true,
      resolveJsonModule: true,
      isolatedModules: true,
      jsx: "react-jsx",
      strict: true,
      skipLibCheck: true,
      noEmit: true,
      types: ["vite/client"],
      paths: {
        "@/*": ["./src/*", `${baseFromTarget}/src/*`],
        "*": ["./node_modules/@types/*", "./node_modules/*"],
      },
    },
    include: ["src"],
  };

  const files = {
    "package.json": `${JSON.stringify(manifest, null, 2)}\n`,
    "tsconfig.json": `${JSON.stringify(tsconfig, null, 2)}\n`,
    ".gitignore": "node_modules/\ndist/\n",
    "vite.config.ts": `import { prototypeConfig } from "${PACKAGE}/vite";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

// The app underneath with this folder's files laid over it; no API, the browser answers (src/prototype).
export default defineConfig(({ command }) =>
  prototypeConfig({ command, root: import.meta.dirname, base: "${baseFromTarget}", app: "${name}", plugins: [react(), tailwindcss()] }),
);
`,
    "src/main.tsx": `// The mock API answers before the app starts: keep this import first.
import "./prototype/install";
import "${relative(path.join(target, "src"), path.join(baseDir, "src", "main"))}";
`,
    "src/prototype/install.ts": `import { fileRoutes, installMockApi, installMockUploads, type MockFiles } from "${PACKAGE}";
import { routes } from "./handlers";

const files: MockFiles = new Map();
installMockUploads(files);
installMockApi({ routes: [...routes, ...fileRoutes(files)] });
`,
    "src/prototype/handlers.ts": `import { shellRoutes, type Route } from "${PACKAGE}";

// Your product's mock: add its routes before the shell's (the first match answers), and keep its example data in
// src/mocks, one file per module. Everything is invented.
export const routes: Route[] = [
  ...shellRoutes({
    user: {
      id: "u-1",
      email: "demo@example.com",
      firstName: "Demo",
      lastName: "User",
      tenantId: "demo",
      tenantName: "Demo",
      // What this person sees follows these: copy the names from the app's permissions.
      permissions: [],
    },
  }),
];
`,
    "README.md": `# ${name} prototype

The real app (\`${posix(path.relative(root, baseDir))}\`) with a few files laid over it, on example data in the browser. It is temporary and is
not a feature. How to build it: the README of \`${PACKAGE}\`.

\`\`\`bash
npm install   # or pnpm install
npm run dev   # the port is "${portName}" of the repository's ports.json
\`\`\`
`,
  };

  for (const [file, content] of Object.entries(files)) {
    mkdirSync(path.dirname(path.join(target, file)), { recursive: true });
    writeFileSync(path.join(target, file), content, { flag: "wx" });
  }
  copyFileSync(path.join(baseDir, "index.html"), path.join(target, "index.html"));
  if (existsSync(path.join(baseDir, ".npmrc"))) copyFileSync(path.join(baseDir, ".npmrc"), path.join(target, ".npmrc"));

  const warnings = [];
  // 0.1.0 is the unreleased version in this package's repository.
  if (ownVersion !== "0.1.0" && ownVersion !== frameworkVersion.replace(/^[\^~]/, "")) {
    warnings.push(`The app is on framework-ui ${frameworkVersion}, this tool is ${ownVersion}: the framework's packages share one version, so raise the app first.`);
  }
  return { target, port, app: name, base: posix(path.relative(root, baseDir)), warnings };
}

export function main(argv) {
  try {
    const { values } = parseArgs({ args: argv, options: { dir: { type: "string" }, base: { type: "string" }, app: { type: "string" }, help: { type: "boolean", short: "h" } } });
    if (values.help) {
      console.log("framework-ui-prototype-create [--dir <product root>] [--base <app folder>] [--app <name>]");
      return 0;
    }
    const result = createPrototype(values);
    console.log(`Created ${posix(result.target)} over ${result.base}. Install there, then start it: it is on port ${result.port}.`);
    for (const warning of result.warnings) console.warn(`Warning: ${warning}`);
    return 0;
  } catch (error) {
    console.error(error.message);
    return 1;
  }
}

// npm runs a bin through a link, so compare the real paths.
if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = main(process.argv.slice(2));
