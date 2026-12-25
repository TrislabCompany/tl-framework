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

// The stylesheet each starter's app loads, and the file beside it that holds the product's look: SaaS, then webapp.
const STYLESHEETS = [
  { sheet: "src/styles/globals.css", theme: "src/styles/theme.css" },
  { sheet: "src/styles.css", theme: "src/theme.css" },
];

/**
 * The prototype's stylesheet over the app's, and its own theme.css. A CSS @import does not go through the overlay, so a
 * theme.css alone would never be read: the prototype takes the whole stylesheet's place and imports the app's.
 */
function styles(target, baseDir, { sheet, theme }) {
  const from = path.dirname(path.join(target, sheet));
  const look = relative(from, path.join(target, theme));
  return {
    [sheet]: `/* The app's styles, then this prototype's own look. */
@import "${relative(from, path.join(baseDir, sheet))}";
/* The form and list kits' classes and default sizes. */
@import "${PACKAGE}/styles.css";
@import "${look}";

/* The app's source is not under this folder, so Tailwind is told to read it, and this one, for their classes. */
@source "${relative(from, path.join(baseDir, "src"))}";
@source "${posix(path.relative(from, path.join(target, "src"))) || "."}";
`,
    [theme]: `/* The prototype's look: override here only the variables you change, under :root for light and .dark for dark, for
   example \`:root { --primary: #2563eb; }\`. Loaded after the app's own theme, so what is not set here stays the app's. */
`,
  };
}

// The app's live connections have no server here. The prototype lays these over the app's providers: connected, and
// silent. Each is written only when the app has that provider.
const SILENT_PROVIDERS = {
  "src/realtime/realtime-provider.tsx": `import { useMemo, type ReactNode } from "react";
import { RealtimeContext, type RealtimeContextValue } from "@/realtime/realtime-context";

// The app's provider opens a SignalR hub. The prototype has no server: this one is connected and never sends an event.
export function RealtimeProvider({ children }: { children: ReactNode }) {
  const value = useMemo<RealtimeContextValue>(
    () => ({ status: "connected", on: () => () => undefined, invoke: () => Promise.resolve() }),
    [],
  );
  return <RealtimeContext.Provider value={value}>{children}</RealtimeContext.Provider>;
}
`,
  "src/sse/sse-provider.tsx": `import type { ReactNode } from "react";
import { SseEventsContext, SseStatusContext, type SseEventsValue, type SseStatusValue } from "@/sse/sse-context";

// The app's provider reads a server-sent event stream. The prototype has no server: this one is connected and silent.
const status: SseStatusValue = { status: "connected", eventCount: 0 };
const events: SseEventsValue = { events: [] };

export function SseProvider({ children }: { children: ReactNode }) {
  return (
    <SseStatusContext.Provider value={status}>
      <SseEventsContext.Provider value={events}>{children}</SseEventsContext.Provider>
    </SseStatusContext.Provider>
  );
}
`,
};

// The webapp starter's sample feature, and the example mock of it that a new prototype gets while the app has it.
const SAMPLE_ITEMS = "src/features/items/api.ts";
const ITEMS_DATA = `
// The example: the app's items, kept in memory. Replace it with your product's routes, or delete it.
let items: { id: number; name: LocalizedText; done: boolean }[] = [
  { id: 1, name: { en: "Order the samples", "sl-SI": "Naroči vzorce" }, done: true },
  { id: 2, name: { en: "Call the supplier", "sl-SI": "Pokliči dobavitelja" }, done: false },
];
const shown = (item: (typeof items)[number]) => ({ ...item, name: localized(item.name) });
const sent = (body: unknown) => body as { name: string; done?: boolean };
`;
const ITEMS_ROUTES = `  { method: "GET", pattern: /^\\/api\\/items$/, handle: () => json(items.map(shown)) },
  {
    method: "POST",
    pattern: /^\\/api\\/items$/,
    handle: ({ body }) => {
      const item = { id: Math.max(0, ...items.map((i) => i.id)) + 1, name: { en: sent(body).name }, done: false };
      items = [...items, item];
      return json(shown(item));
    },
  },
  {
    method: "PUT",
    pattern: /^\\/api\\/items\\/\\d+$/,
    handle: ({ url, body }) => {
      const id = Number(idAt(url, 0));
      const found = items.find((i) => i.id === id);
      if (!found) return problem(404, "No such item.");
      // An unchanged name keeps both languages.
      const name = sent(body).name === localized(found.name) ? found.name : { en: sent(body).name };
      const item = { id, name, done: sent(body).done ?? found.done };
      items = items.map((i) => (i.id === id ? item : i));
      return json(shown(item));
    },
  },
  {
    method: "DELETE",
    pattern: /^\\/api\\/items\\/\\d+$/,
    handle: ({ url }) => {
      items = items.filter((i) => i.id !== Number(idAt(url, 0)));
      return noContent();
    },
  },
`;

/** The prototype's first mock: the demo person, with what the app's first screen needs to open whole. */
function handlers({ overview, sampleItems }) {
  const permissions = [
    // The overview's audit and usage cards say "No access" without these two.
    ...(overview ? ["Permissions.AuditTrails.View", "Permissions.Billing.View"] : []),
    ...(sampleItems ? ["Permissions.Items.Manage"] : []),
  ];
  const imports = sampleItems ? "idAt, json, localized, noContent, problem, shellRoutes, type LocalizedText, type Route" :"shellRoutes, type Route";
  return `import { ${imports} } from "${PACKAGE}";

// Your product's mock: add its routes before the shell's (the first match answers), and keep its example data in
// src/mocks, one file per module. Everything is invented.
${sampleItems ? ITEMS_DATA : ""}
export const routes: Route[] = [
${sampleItems ? ITEMS_ROUTES : ""}  ...shellRoutes({
    user: {
      id: "u-1",
      email: "demo@example.com",
      firstName: "Demo",
      lastName: "User",
      tenantId: "demo",
      tenantName: "Demo",
      // What this person sees follows these: copy the names from the app's permissions.
      permissions: ${JSON.stringify(permissions).replaceAll('","', '", "')},
    },
  }),
];
`;
}

const WHAT = {
  "src/main.tsx": "start of the app: installs the mock API, then loads the app underneath",
  "src/prototype/handlers.ts": "the mock: the demo person, the product's routes and what they answer",
  "src/prototype/install.ts": "puts the mock in front of `fetch` and the file uploads",
  "src/realtime/realtime-provider.tsx": "over the app's: live connection that is connected and silent",
  "src/sse/sse-provider.tsx": "over the app's: event stream that is connected and silent",
  "src/styles/globals.css": "the app's styles, then this prototype's theme",
  "src/styles/theme.css": "the prototype's colours and sizes",
  "src/styles.css": "the app's styles, then this prototype's theme",
  "src/theme.css": "the prototype's colours and sizes",
};

/** The map agents open before they search, and the instructions that send them to it. */
function agentFiles(name, baseFromTarget, written) {
  const theme = written.find((file) => file.endsWith("theme.css"));
  const rows = (belongs) => written.filter(belongs).map((file) => `| \`${file}\` | ${WHAT[file]} |`).join("\n");
  const isLook = (file) => file.endsWith(".css");
  const isStart = (file) => file === "src/main.tsx";
  const app = baseFromTarget;
  return {
    "INDEX.md": `# Index of the ${name} prototype

A map for AI agents: which files to open, so nobody scans the whole repository.

## How to use this index

1. Find your task or screen below and open only those files.
2. Not listed? Search, then add it here.
3. \`npm run check-index\` (part of \`npm run typecheck\`) fails when a source or test file is missing here, or a listed
   path is gone. It does not check the descriptions: correct them when you change a file.

Paths starting with \`../\` are from this folder too; the check reads only the prototype's own files.

## Shared functionality belongs in the framework

**Shared functionality must be part of the framework (\`tl-framework\`), not of this repository.**

1. Before any new module, feature, screen or component, follow "Before you build" in
   [the framework's index](node_modules/${PACKAGE}/INDEX.md) (after \`npm install\`): list what is reused, then build
   the rest.
2. Never copy framework code here. A change or fix to it is made in \`tl-framework\` and arrives as a version bump.
3. If what you need is generic and the framework lacks it, say so: a need a second product has too is a marked
   candidate; at the third, stop and report what could be shared and what moving it affects.

## The repository

| Your task is about | Look in (from this folder) |
| --- | --- |
| The UI prototype on mock data | this index |
| The real app underneath | \`${app}/\` |
| Rules for agents | \`../../AGENTS.md\` |
| Ports | \`../../ports.json\` |

## The overlay: a file that is not here

The prototype is \`${app}\` with the files of this folder laid over it. An import of \`@/…\` takes this folder's \`src\`
file when it exists, else the one in \`${app}/src\`. What is not listed below comes from the app.

## Where to change what

| Task | Files |
| --- | --- |
| New screen | the app's routes and menu file, copied to the same path here; then the page, its mock, texts and tests |
| Answer to an \`/api\` or \`/bff\` call | \`src/prototype/handlers.ts\` |
| Data of a screen | the module's file, \`src/mocks/<module>.ts\` |
| Permission, role | the demo person in \`src/prototype/handlers.ts\` |
${theme ? `| Colour, look | \`${theme}\` |\n` : ""}| Start of the app | \`src/main.tsx\` |

## What comes from the framework

Every module, feature and component this product reuses. Add a row when you start using one.

| What the product uses it for | From the framework | How much (whole module, part of it, component) |
| --- | --- | --- |
| Sign-in, session, profile and notifications of the mock | \`shellRoutes\` | component |
| File uploads of the mock | \`fileRoutes\`, \`installMockUploads\` | component |

## Modules and screens

One table per module, a row per screen. The "Texts" column is the namespace of the screen's texts. "Framework" says
what of the screen comes from the framework: the whole module, the named feature or components, or "no".

| Route | Page | Mock | Texts | Framework |
| --- | --- | --- | --- | --- |

## The prototype's own shared parts

Check here before writing a new one. These serve this product only: cross-product code belongs in the framework.

### Components

| File | What it gives |
| --- | --- |

### Shell and menu

| File | What it gives |
| --- | --- |
${rows(isLook)}

### Hooks and helpers

| File | What it gives |
| --- | --- |

## Mock data and fake backend

A module's mock stands with its screens above. A module file never imports another module's file: they follow each
other through the bus (\`createBus\`).

| File | What it does |
| --- | --- |
${rows((file) => !isLook(file) && !isStart(file))}

## Start of the app

| File | What it does |
| --- | --- |
${rows(isStart)}

## Tests and docs

| File | What it walks |
| --- | --- |
`,
    "AGENTS.md": `# ${name} prototype: rules for AI agents

Open [INDEX.md](INDEX.md) before you search, for every task here. Before you build anything new, list what of it the
framework already has, as that index says. When you add, move or delete a file under \`src\` or
\`tests\`, update it in the same change and run \`npm run check-index\`.
`,
    "CLAUDE.md": "@AGENTS.md\n",
  };
}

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
      typecheck: "tsc -p tsconfig.json && framework-ui-prototype-check-index",
      "check-index": "framework-ui-prototype-check-index",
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

  const stylesheet = STYLESHEETS.find(({ sheet }) => existsSync(path.join(baseDir, sheet)));

  const files = {
    ...(stylesheet ? styles(target, baseDir, stylesheet) : {}),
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
    "src/prototype/handlers.ts": handlers({
      overview: existsSync(path.join(baseDir, "src/pages/overview.tsx")),
      sampleItems: existsSync(path.join(baseDir, SAMPLE_ITEMS)),
    }),
    ...Object.fromEntries(Object.entries(SILENT_PROVIDERS).filter(([file]) => existsSync(path.join(baseDir, file)))),
    "README.md": `# ${name} prototype

The real app (\`${posix(path.relative(root, baseDir))}\`) with a few files laid over it, on example data in the browser. It is temporary and is
not a feature. How to build it: the README of \`${PACKAGE}\`.

\`\`\`bash
npm install   # or pnpm install
npm run dev   # the port is "${portName}" of the repository's ports.json
\`\`\`
`,
  };

  Object.assign(files, agentFiles(name, baseFromTarget, Object.keys(files).filter((file) => file.startsWith("src/")).sort()));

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
