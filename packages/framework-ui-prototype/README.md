# @trislabcompany/framework-ui-prototype

The UI prototype tool of `tl-framework`, published to GitHub Packages at the framework's version ([docs/packages.md](../../docs/packages.md)). It shows a product's pages before its backend exists: a prototype is the product's real app with a few files laid over it, answering its own calls with invented data in the browser.

It works for a SaaS product (the app is `clients/dashboard`) and for a webapp (the app is `web`).

## What a prototype is

- **The real app with a few files laid over it.** `clients/<app>-prototype` holds only what you add or change. Everything else is read from the app in place, so the prototype follows the app.
- **No backend.** The browser answers the calls to `/api/` and `/bff/`. A reload starts the example data over. There are no live connections: the SignalR and server-sent event routes are refused, so an app's live providers are replaced by silent ones (below).
- **Temporary, and not a feature.** It ships nowhere, and `docs/product/` does not change for it.
- **Invented.** One demo story with made-up names, companies, addresses and prices, never a customer's data. Every text on screen is in English and Slovenian.
- **Written to be copied.** Use the app's components, translations, colour variables and lint rules, so that moving an approved screen into the app is a copy.

## Build one

### 1. Give it a port

The port is `app_prototype` of the product's `ports.json` (`admin_prototype` for an app named `admin`). Its position in the product's block is 26 (27), so block `n` has `20000 + 100n + 26`.

```json
{ "block": 7, "ports": { "app_prototype": 20726 } }
```

Add it to the existing `ports` before you create the prototype: without it the command writes nothing and says which port to add. A repository whose port check lists the allowed ports needs the name there too, and its `docs/local-ports.md` describes it.

### 2. Create it

From the app's folder, with the version the app has `framework-ui` at:

```bash
# a SaaS product
cd clients/dashboard
npx --package @trislabcompany/framework-ui-prototype@<version> framework-ui-prototype-create --dir ../..

# a webapp
cd web
npx --package @trislabcompany/framework-ui-prototype@<version> framework-ui-prototype-create --dir ..
```

Run it there, not from the repository's root: the app's `.npmrc` names the registry that has the package, and the root has none, so `npx` answers 404. `--dir` points back at the root. npm still needs a token that can read GitHub Packages, set the way the product installs `framework-ui`.

| Option | Default |
| --- | --- |
| `--base <folder>` | `clients/dashboard` when it exists, else `web` |
| `--app <name>` | the base folder's name, which names `clients/<name>-prototype` |
| `--dir <folder>` | the current folder |

It copies the app's dependencies, package manager, `index.html` and `.npmrc`, and writes:

| File | What it is |
| --- | --- |
| `vite.config.ts` | `prototypeConfig` with the app underneath |
| `src/main.tsx` | Installs the mock API, then starts the app |
| `src/prototype/handlers.ts` | Your mock: the demo person and the product's routes |
| `src/prototype/install.ts` | Puts the mock in front of `fetch`, and the file uploads |
| `tsconfig.json` | `@/x` is the prototype's `src/x`, else the app's |
| `src/styles/globals.css` (a webapp: `src/styles.css`) | The app's stylesheet, then the prototype's theme ([Restyle it](#restyle-it)) |
| `src/styles/theme.css` (a webapp: `src/theme.css`) | The prototype's look, empty at first |
| `INDEX.md` | The map of the prototype's files ([Keep the index](#keep-the-index)) |
| `AGENTS.md`, `CLAUDE.md` | Tell AI agents to open the index before they search |

What else it writes follows the app, so that a new prototype opens clean. Each file is yours to change or delete.

| When the app has | The prototype gets |
| --- | --- |
| `src/realtime/realtime-provider.tsx` | a provider over it that is connected and silent |
| `src/sse/sse-provider.tsx` | a provider over it that is connected and silent |
| `src/pages/overview.tsx` | a demo person who may view audits and billing |
| `src/features/items/api.ts`, the webapp's sample | an example mock of the items in `handlers.ts`, and a demo person who may change them |

The app must be on a framework release that has this package (the framework's packages share one version).

### 3. Run it

Install the app's own dependencies too (its types are read from there), then:

```bash
cd clients/<app>-prototype
npm install      # pnpm install in a pnpm repository
npm run dev
```

`npm run build` builds it and `npm run typecheck` checks its types. GitHub Packages asks for a token, as for the app (the app's `docs/getting-started.md`).

## Keep the index

`INDEX.md` says which files to open for a task, so an AI agent does not read the whole repository. Add each new file to it, with what it is for. It links to [the framework's index](INDEX.md), shipped in this package, for what the framework already gives: add a new component, kit or module page of the framework there. `npm run check-index` (also part of `npm run typecheck`) fails when a source file (code or stylesheet) under `src/` or a test under `tests/` is not named in it, or a named `src/...` or `tests/...` path is gone. It does not check the descriptions.

A prototype made before the command wrote the index adds `INDEX.md` by hand, and the script `"check-index": "framework-ui-prototype-check-index"`.

## Lay files over the app

A file at `src/x` in the prototype replaces the app's `src/x`, for an import of `@/x` and for a relative import inside the app. Add the pages, the routes and the navigation you change; the rest stays the app's. A new file over an app file shows only after the dev server restarts.

- Files of the app's `public/` are served until the prototype has its own `public/` folder, which then replaces it whole.
- A CSS `@import` is not laid over: a file at a path the app's CSS imports, such as `theme.css`, is read only when the prototype's own stylesheet imports it.

## Restyle it

Set the variables you change in the prototype's `theme.css`. It is loaded after the app's own theme, so the rest stays the app's, and the app itself does not change.

```css
:root { --primary: #2563eb; --primary-foreground: #ffffff; --ring: #1d4ed8; }
.dark { --primary: #3b82f6; --primary-foreground: #0f172a; --ring: #60a5fa; }
```

The variables are listed in [framework-ui's README](../framework-ui/README.md#theme). Another layout is not a setting: replace the app's file.

The prototype's stylesheet makes this work: it imports the app's, then the package's `styles.css` and `./theme.css`, and tells Tailwind to read both sources. Keep those lines. A prototype made before the command wrote it adds that file by hand. When the screens are real, the variables move into the app's `theme.css`.

## Mock the API

`shellRoutes` answers the framework's own calls: the session and sign-in, `identity/me` and permissions, the profile and sessions, notifications, translation overrides, and the tenant's theme when you give one. It also answers what the dashboard's overview and shell read: an invented active subscription, and empty usage, limits, invoices, audits and chat channels. `fileRoutes` answers the three steps of an upload. The product adds its own routes before them; the first match answers, and an unknown call under `/api/` or `/bff/` answers 404.

```ts
import { createBus, json, paged, shellRoutes, type Route } from "@trislabcompany/framework-ui-prototype";

export const routes: Route[] = [
  { method: "GET", pattern: /^\/api\/v1\/customers$/, handle: ({ url }) => json(paged(customers, url)) },
  ...shellRoutes({ user, notifications: [{ id: "n-1", type: "info", title: { en: "Hello", "sl-SI": "Živjo" }, body: { en: "…", "sl-SI": "…" } }] }),
];
```

- **Who may do what** is the demo person's `permissions`. `signIn` checks an e-mail and a password, to show the app as different people; without it anything signs in.
- **Languages.** A mocked text is an object keyed by language; any language can be there.
- **Modules** of the example data each keep their own file in `src/mocks/`, and follow each other through a bus, which stands for the backend's events: a module keeps the id and a copy of only the fields it needs.

```ts
const bus = createBus<{ type: "customer.changed"; id: string; name: string }>();
bus.on("customer.changed", ({ id, name }) => renameInOrders(id, name));
bus.publish({ type: "customer.changed", id: "c-1", name: "Demo" });
```

## Forms and lists

A form is a page, not a dialog: `FormPage` with `FormSection`, `TextField`, `TextAreaField`, `SelectField`, `ChipPicker`, `useTried` and `FieldError`; `Crumbs`, `BackLink` and `Fact`. A list is `ListToolbar`, `DataList`, `DataRow`, `RowAction`, `EmptyState`; `usePaged` and `Pager` page anything else. They use `framework-ui` and the app's theme, and link with React Router (7 or 8).

```tsx
<PrototypeKit canOpen={(path) => allowed(path)} pageSizes={{ desktop: 10, phone: 5 }} texts={{ "de-DE": { cancel: "Abbrechen" } }}>
  {children}
</PrototypeKit>
```

The wrapper is optional. The kits' own texts ship in `en-US` and `sl-SI` (`PROTOTYPE_TEXTS`), follow the language on screen, and `texts` adds or changes any language. The sizes are `--control-h`, `--list-row-py` and `--type-row`; set them in your theme.

## When the screens are real

Once approved, the pages and components move into the app, and only the mocked data becomes API calls. Then delete `clients/<app>-prototype` and its port.
