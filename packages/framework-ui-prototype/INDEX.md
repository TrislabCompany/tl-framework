# Index of the framework

A map for AI agents: what the framework already gives a product, so nobody builds it from scratch or scans the
packages to find it. A product's index links here instead of repeating it.

## Before you build: list what is reused

Do this first for every new module, feature, screen or component, before any code or plan:

1. Break the task into its parts and look each one up: [backend modules and building blocks](BACKEND.md),
   [module pages](#module-pages), [components](#components-trislabcompanyframework-ui), plumbing, kits.
2. Show the person the list, one line per part:

   | Part | From the framework | How much |
   | --- | --- | --- |
   | what is needed | the module, feature or component, by name | whole module, part of a module, component, or nothing: build it |

3. Reuse what is listed. Build only what says "nothing", and say why nothing fits.
4. Record it in the product's index, so the next agent sees what comes from the framework.

## How to use this index

1. Look up what you need below; a UI part is imported from the package in its heading.
2. A product has the packages built (`node_modules/@trislabcompany/<package>/dist`): read a type declaration there only
   for the names you use.
3. Source paths are in `tl-framework`, under `packages/`. Never copy this code into a product: a change or fix is made
   there and arrives as a version bump.

## Backend modules and building blocks

[BACKEND.md](BACKEND.md), beside this file, lists every module with its features, the country rule packs and the
building blocks. A product adds a module's package and registers it; it never writes its own version.

## Components: `@trislabcompany/framework-ui`

| You need | Import | Source |
| --- | --- | --- |
| Button | `Button` | `framework-ui/src/ui/Button.tsx` |
| Text input, label, switch | `Input`, `Label`, `Switch` | `framework-ui/src/ui/Input.tsx`, `framework-ui/src/ui/Label.tsx`, `framework-ui/src/ui/Switch.tsx` |
| Choice with search | `Combobox` | `framework-ui/src/list/Combobox.tsx` |
| Dialog, side sheet, menu | `Dialog`, `Sheet`, `DropdownMenu` | `framework-ui/src/ui/Dialog.tsx`, `framework-ui/src/ui/DropdownMenu.tsx` |
| Card, badge, avatar, loading shape | `Card`, `Badge`, `Avatar`, `Skeleton` | `framework-ui/src/ui/Card.tsx`, `framework-ui/src/ui/Badge.tsx`, `framework-ui/src/ui/Avatar.tsx`, `framework-ui/src/ui/Skeleton.tsx` |
| Toast | `toast`, `Toaster` | `framework-ui/src/ui/Toaster.tsx` |
| Class names, the kit's own texts | `cn`, `KIT_TEXTS` | `framework-ui/src/ui/cn.ts`, `framework-ui/src/ui/texts.ts` |
| List page: header, search, filters, rows, pager, empty and loading | `EntityPageHeader`, `EntitySearch`, `EntityFilterPill`, `EntityListCard`, `EntityPager` and the other `Entity*` | `framework-ui/src/list/EntityShell.tsx`, `framework-ui/src/list/index.ts` |
| Detail page: hero, stats, sections | `EntityDetailHero`, `EntityDetailStat`, `EntityDetailSection` | `framework-ui/src/list/EntityDetail.tsx` |
| Field with label, error band, page hero, icon tile | `Field`, `ErrorBand`, `PageHero`, `ToneIconTile` | `framework-ui/src/list/Field.tsx`, `framework-ui/src/list/ErrorBand.tsx`, `framework-ui/src/list/PageHero.tsx`, `framework-ui/src/list/ToneIconTile.tsx` |
| Files of a record: list, upload, download | `Attachments`, `createFilesClient` | `framework-ui/src/files/Attachments.tsx`, `framework-ui/src/files/filesClient.ts` |
| Bot check of a public form | `Turnstile` | `framework-ui/src/turnstile/Turnstile.tsx` |

## App plumbing: `@trislabcompany/framework-ui`

| You need | Import | Source |
| --- | --- | --- |
| Translations, language switch | `createFrameworkI18n`, `namespacesFromGlob`, `LanguageSwitch` | `framework-ui/src/i18n/createI18n.ts`, `framework-ui/src/i18n/LanguageSwitch.tsx`, `framework-ui/src/i18n/languages.ts` |
| Money, numbers, dates | `formatMoney`, `formatNumber`, `formatDate`, `formatDateTime` | `framework-ui/src/i18n/format.ts` |
| Who is signed in and may do what | `SessionProvider`, `useSession`, `useCan`, `Can` | `framework-ui/src/session/SessionProvider.tsx` |
| Calls to the API, sign-in routes | `createApiClient`, `ApiError`, `getBffSession`, `signOut`, `trimTrailingSlashes` | `framework-ui/src/bff/apiClient.ts`, `framework-ui/src/bff/bffSession.ts`, `framework-ui/src/bff/trimTrailingSlashes.ts` |
| Browser error reports | `installClientErrorReporting`, `ClientErrorBoundary` | `framework-ui/src/bff/clientErrors.ts`, `framework-ui/src/bff/ClientErrorBoundary.tsx` |
| Theme, font, Tailwind colours, dark mode | `theme.css`, `fonts.css`, `tailwind.css`, `applyColorScheme` | `framework-ui/src/theme/theme.css`, `framework-ui/src/theme/fonts.css`, `framework-ui/src/theme/tailwind.css`, `framework-ui/src/theme/colorScheme.ts` |

## Prototype kits and mock: `@trislabcompany/framework-ui-prototype`

| You need | Import | Source |
| --- | --- | --- |
| Form page: sections, fields, chips, breadcrumbs, facts | `FormPage`, `FormSection`, `TextField`, `TextAreaField`, `SelectField`, `ChipPicker`, `useTried`, `FieldError`, `Crumbs`, `BackLink`, `Fact` | `framework-ui-prototype/src/kit/form.tsx` |
| List: toolbar, rows, row actions, empty, pages | `ListToolbar`, `ChoiceBar`, `DataList`, `DataRow`, `RowAction`, `EmptyState`, `usePaged`, `Pager` | `framework-ui-prototype/src/kit/list.tsx` |
| The kits' texts, rows per page | `PrototypeKit`, `PROTOTYPE_TEXTS` | `framework-ui-prototype/src/kit/context.tsx`, `framework-ui-prototype/src/styles.css` |
| Mock routes and answers | `Route`, `json`, `paged`, `problem`, `noContent`, `idAt`, `installMockApi` | `framework-ui-prototype/src/mock/http.ts`, `framework-ui-prototype/src/mock/mockApi.ts` |
| The framework's own API calls, texts by language | `shellRoutes`, `localized` | `framework-ui-prototype/src/mock/shell.ts` |
| File uploads in the mock | `fileRoutes`, `installMockUploads` | `framework-ui-prototype/src/mock/files.ts` |
| Events between modules of the example data | `createBus` | `framework-ui-prototype/src/bus.ts` |
| Lay files over the app | `prototypeConfig` from `/vite` | `framework-ui-prototype/src/vite/config.ts`, `framework-ui-prototype/src/vite/overlay.ts`, `framework-ui-prototype/src/vite/index.ts` |

## Module pages

A product mounts these in its router from the module's routes; it does not build them.

| Pages | Import | Source |
| --- | --- | --- |
| Users, roles, groups, sessions, audits, security, sign-in policy, invitation | `IDENTITY_ROUTES`, `IdentityProvider`, `identityTranslations` from `@trislabcompany/module-identity` | `module-identity/src/routes.ts`, `module-identity/src/index.ts` |
| Parties (people and companies), party picker | `PARTIES_ROUTES`, `PartiesProvider`, `PartyPicker` from `@trislabcompany/module-parties` | `module-parties/src/routes.ts`, `module-parties/src/index.ts` |

## Checks

| Command | Fails on |
| --- | --- |
| `framework-ui-check-colors` | a colour written in code instead of a theme variable |
| `framework-ui-check-i18n <locales>` | a missing or oversized translation file or key |
| `framework-ui-prototype-check-index` | a prototype's file missing from its `INDEX.md`, or a listed path that is gone |

Guides: the `README.md` of each package.
