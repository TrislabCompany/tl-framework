---
paths:
  - "src/Modules/Translations/**"
  - "src/Tests/Integration.Tests/Tests/Translations/**"
---

# Module: Translations

Texts a product changes without a release: overrides by language, namespace and key, for the back end's catalogs (`IdentityResources`) and the front ends' namespaces (`dashboard.settings`) alike. Supports both tenancy modes (`TenancyModes.All`). Module `Order = 150`; the order doesn't matter, because the module replaces the default `ITranslationOverrides` (`NoTranslationOverrides`) whenever it registers. How the overrides fit the localizer and the front ends: `localization.md`.

**Entities / DbContext:** `TranslationOverride` (`Culture`, `Namespace`, `Key`, `Value`, `UpdatedAtUtc`; unique per culture, namespace and key), `TranslationsDbContext`, schema `translations`. The entity is `IGlobalEntity`: the overrides belong to the product. `TranslationOverrideStore` reads them inside `tenants.Use(null)`, so a tenant with its own database never hides them; keep it that way.
**Areas:** the anonymous `GET /overrides?lng=&ns=` (strong ETag, `Cache-Control: no-cache`, 304), and `GET /overrides/all`, `PUT /overrides`, `DELETE /overrides/{id}` for the product admin.

## Rules of this module

- **Both caches stay.** All overrides are one HybridCache entry (`CacheKeys.TranslationOverrides`, tag `CacheKeys.Tags.Translations`). Every write calls `TranslationOverrideStore.InvalidateAsync` after `SaveChanges`. The host must enable caching (`AddTrislabPlatform` with `EnableCaching = true`): the store needs `HybridCache`. The browser caches the anonymous read and revalidates it with the ETag; never send `no-store` or drop the ETag.
- **The product admin only.** The permissions (`Permissions.Translations.Overrides.View`, `.Manage`) are Admin permissions, not `IsRoot`: a single-tenant product has no root tenant, so a root-only permission could never be granted there. `RequireProductOperator` then limits the product admin endpoints to the root tenant in multi-tenant mode. Every new product admin endpoint needs both.
- **A load never fails a request.** `UseTrislabLocalization` loads the overrides once per request and logs a failure (the database down, the table not migrated) instead of failing the request; the localizer then answers from the last snapshot or the catalog files. `TranslationOverridesWarmup` loads them at start, so work outside a request (jobs, event handlers, e-mails) sees them before the first request; after that it sees what the last request on that node loaded.
- **A back-end text must format.** For a namespace ending in `Resources`, `SetTranslationOverrideCommandValidator` refuses a text that `string.Format` can't take; the localizer also falls back to the catalog file when an override can't take a call's arguments.
- **Other nodes** see a change within the in-memory expiry (2 minutes; no L1 backplane, `caching.md`).
