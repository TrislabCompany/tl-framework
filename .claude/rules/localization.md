---
paths:
  - "src/BuildingBlocks/Core/Localization/**"
  - "src/BuildingBlocks/Web/Localization/**"
  - "src/Modules/*/Modules.*/Localization/**"
  - "**/Localization/*/*.json"
  - "src/Modules/Translations/**"
  - "packages/*/src/i18n/**"
---
# Localization (i18n)

`src/BuildingBlocks/Core/Localization/` + per-module `Localization/` folders. Read before adding any user-facing message (exception, validation, API error). **The client's culture decides which words the client reads; it never decides how the API formats numbers or dates.**

## Culture negotiation (already wired — don't re-add)

`AddTrislabLocalization()` / `UseTrislabLocalization()` (`BuildingBlocks/Web/Localization/`) negotiate the request **UI** culture in this order: `?culture=` query → `locale` JWT claim (`UserLocaleRequestCultureProvider`) → `Accept-Language` → the product's default language. Every response carries `Content-Language`. The product's languages are **one setting**, `LocalizationOptions:Languages` (specific tags, en-US always among them) with `LocalizationOptions:DefaultCulture`, checked at start (`TrislabLocalizationOptions.Validated`) and injected as the singleton `ProductLanguages`; it defaults to the framework's own languages, `SupportedCultures.Tags`. Check a tag against `ProductLanguages`, never against `SupportedCultures.Tags`. The culture is set before endpoints and the exception handler run, so any `IStringLocalizer` resolved downstream picks up the request culture automatically.

**`CultureInfo.CurrentUICulture` only — `CurrentCulture` stays invariant.** An API that emits JSON must not shift `ToString()`, `Parse()` or interpolation per request; both React apps format at the presentation layer. `RequestLocalizationMiddleware` assigns both cultures unconditionally, so the culture half is pinned rather than left alone: `DefaultRequestCulture` carries `(InvariantCulture, configured default)` and `SupportedCultures` is `null` so the middleware skips culture filtering. Do **not** "fix" this by adding `AddSupportedCultures(...)`; `Formatting_culture_stays_invariant_while_ui_culture_negotiates` fails if you do.

The languages are **specific tags only**, no neutrals. A request asking for a bare `sl`, or for an unsupported variant like `en-GB`, resolves to the default rather than being served a language it was not translated into. The React apps canonicalize variants onto supported tags (`toCanonical` in `framework-ui`) before calling the API, so app traffic is unaffected; a hand-rolled client sending bare `sl` gets the default. The framework ships a new language by adding its tag to `SupportedCultures.Tags` and a `Localization/{tag}/<Marker>.json` per catalog; a product offers it by listing it in `LocalizationOptions:Languages` and adding its front ends' catalogs.

## Catalogs — JSON, one marker per catalog

- **Core (`SharedResources`)** — generic / cross-cutting messages: ProblemDetails titles (`Error.*`), cross-module errors (`Error.TenantContextRequired`, `Error.NoCurrentUser`, …), and shared validation (`Validation.*`).
- **Per module (`<Module>Resources`)** — domain-specific messages owned by the module: `src/Modules/<Module>/Modules.<Module>/Localization/<Module>Resources.cs` (marker `public sealed class <Module>Resources;`) + `Localization/en-US/<Module>Resources.json` + `Localization/sl-SI/<Module>Resources.json`, which must have every key.

A catalog file is a flat JSON object of key and text, the layout of the front ends' catalogs: `Localization/{culture}/{Marker}.json`, embedded as `i18n/{culture}/{Marker}.json` by `src/Directory.Build.props` (the culture is a folder, so MSBuild never makes a satellite assembly of it). `TranslationCatalog` (Core) finds a catalog by its marker's **short name**, reads each file once on its first use and keeps it in memory for the life of the process; `JsonStringLocalizerFactory` (Web) replaces the resource-manager factory. Folders are **specific** cultures (`sl-SI`, never a neutral `sl`). `en-US` is the ultimate fallback: a key resolves as the product's override in the UI culture → the UI culture's file → its parents → the en-US override → the en-US file → the key itself (`ResourceNotFound`). A file holds at most 300 keys; split a bigger one by feature into a catalog with its own marker.

Key naming: `Error.<Module>.<Case>` for domain messages (`Catalog.ProductNotFound`), `Error.<CrossCutting>` / `Validation.<Case>` for Core. PascalCase. Placeholders are `{0}`, `{1}` (`string.Format` via the localizer) — **not** the frontend's `{{name}}`.

**Placeholder arguments must be culture-insensitive.** The localizer's indexer calls `string.Format` under `CurrentCulture`, which is invariant (above). Pass `int`/`long`/`string`/enum — never a `double`, `decimal`, `DateTime` or `TimeSpan.TotalX`, which would render with an invariant separator instead of the reader's. Where a count is conceptually whole, expose it as an `int` at the source rather than converting at the call site (see `GetAuditsQueryHandler.MaxWindowDays` next to `MaxWindow`). Money and dates belong in structured response fields formatted by the client, not interpolated into a message.

## Exceptions — localize at the boundary, log stays English

Throw with the **English message** as `Exception.Message` (used for logs and fallback) and attach the resource key with `.Localized(...)` on any `CustomException` subclass. **Never** pre-localize the message at the throw site.

```csharp
// domain message -> module catalog (the marker type names the catalog)
throw new NotFoundException($"Product {id} not found.")
    .Localized<CatalogResources>("Catalog.ProductNotFound", id);

// cross-cutting message -> Core catalog (no type argument = SharedResources)
throw new UnauthorizedException("Tenant context is required.")
    .Localized("Error.TenantContextRequired");
```

`.Localized` returns the same instance, so `throw` keeps the subclass and its status code. Its arguments are `params object[]`: pass a list as one string (`string.Join(", ", ids)`), because a `string[]` argument binds as the whole argument array and only its first item reaches `{0}`; never pass a `null` array. `MessageKey`, `MessageArgs` and `ResourceSource` have private setters: `.Localized` is the only way to set them. The BCL wrappers (`LocalizedKeyNotFoundException`, `LocalizedUnauthorizedAccessException`) do not derive from `CustomException` and keep the `{ MessageKey = …, ResourceSource = … }` initializer.

`GlobalExceptionHandler` resolves `Title` (by status) and `Detail` (via `MessageKey` + `ResourceSource`) under the request culture, and falls back to `Exception.Message` when the key is missing (`ResourceNotFound`) or malformed (`FormatException`). Migration is therefore incremental: an un-migrated `throw new NotFoundException("...")` still renders its English literal.

**Do NOT** set `ProblemDetails` from a localized string in logs — the handler logs `Exception.Message` (English) and the type name, never the translated body.

## Validators — inject the localizer, defer resolution

```csharp
public sealed class XCommandValidator : AbstractValidator<XCommand>
{
    public XCommandValidator(IStringLocalizer<SharedResources> localizer)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => localizer["Validation.NameRequired"]);
    }
}
```

Always the `.WithMessage(_ => localizer["Key"])` lambda (resolution is deferred to `Validate()`, under the request culture) — never `.WithMessage(localizer["Key"])`. **Catalog choice:** inject `IStringLocalizer<SharedResources>` for genuinely shared/generic validation (`Validation.*` already in Core, reuse them), or `IStringLocalizer<<Module>Resources>` for module-specific validation messages kept in the module's own catalog. DI provides the localizer automatically (`AddValidatorsFromAssembly` + `AddTrislabLocalization` + the module's own `AddLocalization`); nested validators (`Include(new PagedQueryValidator<T>(localizer))`) receive it from the parent.

## Known behaviour (documented, not bugs)

- **The `locale` claim lags a language switch by one token.** The culture provider reads the JWT `locale` claim, so a switch does not reach the API until the next token issue. The front-end persists the choice to the profile and re-mints, so it converges; in the window between, the shell can be in the new language while an API error still comes back in the old one. Deliberate: the alternative is a per-request DB read on every authenticated call.
- **Impersonation carries the product admin's language, not the target's.** `StartImpersonationCommandHandler` strips the target's `locale` claim so the product admin keeps reading in their own language, and the cross-app handoff URL carries `locale` because the dashboard is normally on a different origin and cannot read admin's `tl.admin.lng`. During impersonation the switcher is client-side only — it must not PUT onto the impersonated user's profile.
- **SignalR does not carry the app locale.** The hub client builds its own requests instead of going through `apiFetch`, so `Accept-Language` on the negotiate is the browser's. Applies to every session. `handoff-locale.spec.ts` names the exception explicitly so any *other* channel that stops carrying the locale fails the test.

## Overrides — texts a product changes without a release

The Translations module (`src/Modules/Translations`) keeps overrides by language, namespace and key. A namespace is a back-end catalog (`IdentityResources`) or a front-end namespace (`common`, `dashboard.settings`). The overrides are **global** (`IGlobalEntity`, read with no tenant so a tenant database never hides them) and managed only by the product's product admin: the root tenant in multi-tenant mode, the Admin in single-tenant mode (`RequireProductOperator`).

**Cached on the server.** All overrides are one HybridCache entry (`CacheKeys.TranslationOverrides`, tag `CacheKeys.Tags.Translations`); a write clears the tag. `UseTrislabLocalization` calls `ITranslationOverrides.LoadAsync` once per request, an in-memory hit almost always, so the synchronous localizer answers from the loaded snapshot. Other nodes see a change within the local expiry (no L1 backplane, `caching.md`). Without the module, `NoTranslationOverrides` applies and nothing is read.

**Cached in the browser.** `GET /api/v1/translations/overrides?lng=&ns=` is anonymous and answers a flat object with a strong `ETag` and `Cache-Control: no-cache`: the browser keeps it and revalidates, and an unchanged set is a 304 with no body. `framework-ui` (`createFrameworkI18n({ overrides })`) fetches it after each namespace's own file, which the starters serve content-hashed and cached for a year.

Never drop either cache; a translation change that reads the database or the catalog files per request is wrong. A failed load never fails a request: the localizer keeps the last snapshot or the catalog files. Work outside a request (jobs, event handlers, e-mails) sees the overrides the module loaded at start or the last request on that node loaded. The module's own rules: `modules/translations.md`.

## Front ends (`packages/framework-ui`)

`createFrameworkI18n` keeps en-US for the app shell eager and loads every other namespace and language **only when used**: `lazy` (en-US per route) and `languages` (one loader per language and namespace, `namespacesFromGlob(import.meta.glob("./sl-SI/*.json"))`). `loadNamespaces` loads a route's namespaces in en-US and in the language on screen; `changeLanguage` loads the namespaces in use in the new language before switching. `framework-ui-check-i18n <locales>` fails a starter's CI on a missing key or namespace, a changed `{{placeholder}}` (plural forms folded), a file over 300 keys, or first-screen texts (`--eager`) over their byte budget.

## Tests (required with every catalog change)

- **Parity** — add every new key to the en-US file **and** to `sl-SI`: every text ships in both languages, and the build fails on a key `sl-SI` lacks (`Every_Neutral_Key_Has_A_Translation_In_Every_Supported_Language`). It also fails on a `sl-SI` key en-US does not have (an orphan, usually a renamed or deleted key), on a `sl-SI` value whose `{n}` placeholders differ from the English one, on a file over 300 keys and on a culture folder that is not a framework language (a typo such as `sl-si` would never load). At run time a missing key would still fall back to English. Applies to Core and every `<Module>Resources`. Per-catalog tests live in each module's test project; `CatalogParityTests` in `Architecture.Tests` enumerates every module catalog generically, so a **new** module catalog is covered without adding a test.
- **Code → catalog guard** — `LocalizedKeyReferenceTests` (`Architecture.Tests`) scans `src/BuildingBlocks` and `src/Modules` for every literal key passed to `.Localized<T>(…)`, `.Localized(…)`, a wrapper's `MessageKey = "…"` and `localizer["…"]`, and fails when the key is missing from the en-US file of the catalog it targets or when the entry's `{n}` placeholders need more arguments than the call passes. This is what catches a typo or the wrong catalog, which would otherwise fall back to English (or show the raw key) silently. It resolves a `…localizer` / `…Localizer` name through the file's `IStringLocalizer<T>` declaration, so a localizer of unknown type fails too; a localizer field named otherwise is not scanned. Only string-literal keys are checked: a `.Localized(...)` call whose key is a variable fails until the site is listed in `NonLiteralKeySites`, and an indexer with a variable key (`localizer[titleKey]`) is skipped entirely, so keep those lookups few and covered by a test of their own.
- Build validators/handlers with a real localizer from the embedded catalog via `SharedResourcesLocalizerFactory.Create()` (test-project `Support/` helper, which calls `AddTrislabTranslations()`), not a stub. A validator that checks a language tag takes `ProductLanguages.FrameworkDefault` in a unit test.

## Emails / background handlers

Integration-event handlers run without an HTTP request, so there is no negotiated culture. Localizing outbound emails needs the recipient's stored locale propagated to the handler — **not yet implemented** (tracked for a future PR); email bodies stay English for now.
