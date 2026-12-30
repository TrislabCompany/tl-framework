# @trislabcompany/framework-ui

The shared React UI of `tl-framework`, published to GitHub Packages at the framework's version ([docs/packages.md](../../docs/packages.md)). The starters `tl-product-webapp` and `tl-product-saas` build their front ends on it.

It holds the Trislab theme, the UI kit, the client of the product's BFF and the session with its permissions, i18n, the bot check of public forms and a record's attachments. English (`en-US`) and Slovenian (`sl-SI`) ship with the framework, and every text is in both.

| Export | What it does |
| --- | --- |
| `createFrameworkI18n(options)` | One i18next instance, set up as every framework app runs it:<br>- en-US catalogs eager (the app shell) or lazy (per route, `loadNamespaces`);<br>- every other language one lazy file per namespace, loaded only when a route on screen uses it, and before a switch (`changeLanguage`);<br>- the product's overrides (`overrides`) applied over each namespace, revalidated by the browser with an ETag;<br>- the user's choice kept per app in localStorage, and `?culture=` honoured;<br>- variants mapped onto the supported tags;<br>- the document's `lang` kept in step |
| `namespacesFromGlob(modules)` | Turns `import.meta.glob("./sl-SI/*.json")` into loaders by namespace, for `languages` |
| `framework-ui-check-i18n <locales>` | A command that fails on a namespace or key missing from a language, a changed `{{placeholder}}` (plural forms folded), a file over 300 keys (`--max-keys`), or first-screen texts (`--eager common,auth`) over 24 KiB (`--max-eager-kb`). `checkCatalogs` is the same check as a function |
| `LanguageSwitch` | A native, accessible select of the languages, each named in its own words. Unstyled; `onChanged` saves the user's `locale` through the API |
| `formatDate`, `formatDateTime`, `formatNumber`, `formatMoney` | Format a value in the language on screen. The API sends values, never formatted text |
| `SUPPORTED_LANGUAGES`, `toCanonical`, `fallbackChain`, `missingKeyFallback` | The language rules the API follows too (`SupportedCultures.Tags`) |
| `theme.css`, `fonts.css`, `tailwind.css` | The Trislab theme as CSS variables, Inter, and the variables as Tailwind colours ([Theme](#theme)) |
| `applyColorScheme(scheme)` | Light, dark, or as the operating system says: puts the class `dark` on `<html>` |
| `framework-ui-check-colors` | A command that fails on a colour written into code instead of a theme variable ([Theme](#theme)) |
| `createFilesClient(options)` | A client of the Files module's endpoints: an owner's files, the three-step upload (presigned URL, PUT to storage, finalize), a download URL, delete. Pass the app's authenticated `fetch`; the bytes go to storage with the browser's own, so storage never sees a token. Errors are `FilesRequestError`, with the API's `traceId` |
| `Attachments` | The files of one record (`ownerType`, `ownerId`): list with sizes, upload, download, delete (only on the user's own files, `currentUserId`), "Show more" by page, busy and error states. Native controls, unstyled but for theme variables; texts in English and Slovenian (`ATTACHMENTS_TEXTS`, override with `texts`). The owning module registers an `IFileAccessPolicy` for the owner type ([modules.md](../../docs/modules.md)) |
| `Button`, `Input`, `Label`, `Badge`, `Card`, `Dialog`, `Sheet`, `DropdownMenu`, `Switch`, `Skeleton`, `Avatar`, `cn` | The UI kit on the theme's variables (Radix for the dialog, menu and label). Its few texts are in both languages (`KIT_TEXTS`) and follow the language on screen |
| `Toaster`, `toast` | The app's toasts (sonner): a product mounts one `<Toaster />` near its root, and the product and every module package call `toast.success(...)` and `toast.error(...)` from here, so they reach the same one |
| `EntityPageHeader`, `EntitySearch`, `EntityFilterPill`, `EntityPager`, `EntityListCard` and the other `Entity*` parts, `Combobox`, `Field`, `ErrorBand`, `PageHero`, `ToneIconTile` | The list and detail pages every module builds: a header with the count (in words, from the page), search, filters, pages, rows, empty and loading states, the detail's hero, stats and sections. `EntityDetailBack` links with React Router |
| `createApiClient(options)`, `ApiError` | The browser's client of the API, through the product's BFF on its own origin: `/api/v1` paths only (another origin is refused), the BFF's cookie, the `X-CSRF` header on every unsafe call, never a token. A failed call is an `ApiError` with the status, the error's `code` (`Identity.SsoRequired`), its `errors`, the validator's `fieldErrors` and the `traceId`. `onUnauthorized` hears a 401 (the session ended) |
| `installClientErrorReporting(options)`, `createClientErrorReporter`, `ClientErrorBoundary`, `reportRenderError` | Reports the browser's errors to the BFF (`POST /bff/client-errors`, ADR-017). Call `installClientErrorReporting({ appVersion })` once at start-up: it hooks `error` and `unhandledrejection` and returns the `reporter`. Wrap the app in `<ClientErrorBoundary reporter={reporter} fallback={...}>`, or pass `reportRenderError(reporter)` to an existing boundary's `onError`. It sends the message, the stack, the component stack, the source, the route without its query and fragment and the version, with `X-CSRF`: never a cookie value or form data. Each distinct error once, at most 10 per page load, nothing when `enabled: false` or under a test runner, and its own failures are swallowed |
| `getBffSession`, `signOut`, `ssoLoginUrl`, `acceptInvitationBySso`, `submitSsoTwoFactor`, `readSsoError` | The BFF's own routes: the session, sign-out (the BFF revokes it), a provider's sign-in (a return address on this origin only), accepting an invitation by SSO with a posted form (the token is in no URL), the authenticator code after SSO, and the code of a refused SSO sign-in (`?ssoError=`) |
| `SessionProvider`, `useSession`, `useCan`, `Can` | Who is signed in (`/identity/me`) and what they may do (`/identity/permissions`), read once for every page and module package. `Can` hides what the permissions don't allow; the API still checks every call. `refresh` reads them again, after a sign-in or the realtime notice `UserInfoChanged` |
| `Turnstile`, `TURNSTILE_HEADER` | Cloudflare Turnstile, the bot check of a public form; the token goes in `X-Turnstile-Token` to an endpoint with `RequireTurnstile()` ([bot-protection.md](../../docs/bot-protection.md)) |

```tsx
import { createFrameworkI18n, LanguageSwitch, namespacesFromGlob } from "@trislabcompany/framework-ui";
import common from "./locales/en-US/common.json";

export const i18n = createFrameworkI18n({
  storageKey: "my-product.web",
  eager: { common },
  lazy: { billing: () => import("./locales/en-US/billing.json") },
  // One small chunk per namespace, with a content hash in its name: the web server caches it for a year.
  languages: { "sl-SI": namespacesFromGlob(import.meta.glob("./locales/sl-SI/*.json")) },
  // The product's overrides, from the Translations module; the browser revalidates them with their ETag.
  overrides: { url: "/api/v1/translations/overrides", namespace: (ns) => `web.${ns}` },
});

await i18n.init(config.PUBLIC_DEFAULT_LANGUAGE); // the deployment's default, from /config.json

<LanguageSwitch changeLanguage={i18n.changeLanguage} onChanged={(locale) => saveLocale(locale)} />;
```

```tsx
import { Can, SessionProvider, createApiClient, useSession } from "@trislabcompany/framework-ui";

export const api = createApiClient({ onUnauthorized: () => window.location.assign("/login") });

<SessionProvider client={api}>
  <App />
</SessionProvider>;

// In a page: the API answers 403 anyway; the button is hidden so nobody clicks it.
<Can permission="Permissions.Users.Create">
  <Button onClick={invite}>Invite</Button>
</Can>;
```

```tsx
import { Attachments, createFilesClient } from "@trislabcompany/framework-ui";

const files = createFilesClient({ fetch: apiFetch }); // the app's fetch, with the token and tenant

<Attachments client={files} ownerType="Ticket" ownerId={ticket.id} category="Document" currentUserId={user.id} />;
```

## Theme

Every framework app looks like Trislab by default: dark slate, the orange accent `#f97316`, Inter and a radius of `0.75rem`, the colours of the Trislab website. They are CSS variables with the shadcn names (`--background`, `--foreground`, `--primary`, `--primary-foreground`, `--muted`, `--border`, `--ring`, `--radius`, `--font-sans`, …), light by default and dark under the class `dark`.

```css
/* src/styles.css of the app */
@import "@trislabcompany/framework-ui/theme.css";
@import "@trislabcompany/framework-ui/fonts.css"; /* Inter; leave it out for another font */
@import "./theme.css"; /* the product's own look, the only file with colours */
```

With Tailwind CSS v4, add `@import "tailwindcss";` first and `@import "@trislabcompany/framework-ui/tailwind.css";` after the theme, so `bg-primary`, `text-muted-foreground` and `rounded-lg` follow it. It also makes Tailwind scan the package, so the UI kit's classes are built in the app, and adds the kit's type scale (`text-display-page`) and dialog animations.

**A product changes its look in one file**, its own `theme.css`, which overrides only the variables it needs:

```css
:root { --primary: #2563eb; --primary-foreground: #ffffff; --primary-text: #1d4ed8; --ring: #1d4ed8; }
.dark { --primary: #3b82f6; --primary-foreground: #0f172a; --primary-text: #60a5fa; --ring: #60a5fa; }
```

Keep the contrast: every `--*-foreground` needs 4.5:1 on its colour, and `--primary-text` and `--muted-foreground` on `--background`, `--card` and `--muted` (WCAG 2 AA). The framework's own values are checked by `theme.test.ts`.

**No raw colours outside a `theme.css`.** `framework-ui-check-colors src` fails on a hex value, a colour function (`rgb(`, `oklch(`, …) or Tailwind's own palette (`bg-red-500`, `text-white`) in CSS or in a script. A `theme.css` is not checked. A colour that must stay fixed, such as a logo's, gets the comment `raw-color-allowed: <why>` on its line. Run it with the app's other checks.

Peer dependencies: `react` and `react-dom` 19, `react-router` 7 or 8, `i18next` 26, `react-i18next` 17, `i18next-browser-languagedetector` 8. Dependencies: `@fontsource-variable/inter` 5, for `fonts.css`; the Radix primitives, `class-variance-authority`, `clsx`, `tailwind-merge` and `lucide-react`, for the UI kit.

## Working on it

`npm ci`, then `npm test`: the type check, Vitest, the build, and `framework-ui-check-colors` on the package's own `src`. In a clone, `node cli/check-colors.mjs <folder>` needs `npm run build` first. `ci / ci` runs `npm test` for every package in `packages/`. A release tag publishes it (`.github/workflows/packages.yml`).

Vitest has three projects ([vitest.config.ts](vitest.config.ts)):

| Project | Files | What it checks |
| --- | --- | --- |
| `unit` | `*.test.ts(x)` | In Node: the logic, the theme's contrast as numbers, the colour check |
| `browser` | `*.browser.test.tsx` | In Chromium, through Playwright, with the theme's CSS and Inter loaded: each component's behaviour (keyboard, busy and error states), the WCAG 2.2 AA rules of axe, contrast included, and screenshots of every component in light and dark |
| `kit` | `src/ui` and `src/list` `*.browser.test.tsx` | The UI kit in Chromium, with Tailwind building its classes as in an app (`src/testing/kit.css`): texts in both languages and axe. Tailwind stays out of `browser`, so the theme's screenshots keep its CSS exactly as written |

- **First run:** `npx playwright install chromium`.
- **The screenshots** are kept for Linux, the platform of CI, in `src/**/__screenshots__`; on Windows and macOS those tests are skipped. After a change to how a component or the theme looks, `npm run test:screenshots` makes them again in Playwright's Linux image (Docker needed). Look at each image before committing it.
- **A new component** gets a `*.browser.test.tsx` and a place in the page of all components, `src/testing/Specimen.tsx`, so axe and the screenshots cover it.
- **Whole pages** are tested in the starters, where they live. Once the upgrade rehearsal exists, their Playwright tests are to run in it against each framework release.
