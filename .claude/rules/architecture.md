---
paths:
  - "src/**/*.cs"
  - "src/**/*.csproj"
  - "src/Directory.*.props"
---

# Architecture rules

Modular Monolith + Vertical Slice Architecture (VSA). Read this before adding/moving modules or touching wiring.

## Layers & dependency direction

```text
Host (composition root: a product's, or the test host)  →  Modules.{Name} (runtime)  →  Modules.{Name}.Contracts (public API)
                         →  BuildingBlocks (shared framework)
```

- **BuildingBlocks** (`src/BuildingBlocks/`) — Core, Persistence, Web, Caching, Eventing, Storage, Quota, Jobs, Mailing, Tenancy, Shared. Consumed by all modules.
- **Modules** (`src/Modules/{Name}/`) — bounded contexts. Each = a runtime project (internal, with its own `Migrations/`) + a `.Contracts` project (public API: commands, queries, events, DTOs, service interfaces).
- A module **MUST NOT** reference another module's runtime project — only its `.Contracts`. Enforced by `Architecture.Tests` (NetArchTest).

## Module = runtime + Contracts

```text
Modules.Identity/            ← runtime (internal): handlers, services, domain, data
Modules.Identity.Contracts/  ← public: ICommand/IQuery types, DTOs, events, service interfaces
```

Cross-module communication: through Contracts service interfaces or integration events only. A module owns its schema (the `Schema` constant of its DbContext) and never names another module's. `ModuleBoundaryChecks` in `Trislab.Framework.Testing` enforces both, for the framework and for every product (`docs/modules.md`, "Module boundary checks in a product").

## When code belongs here: the rule of three (ADR-012)

A module or building block is added here when three products need it, or when a proposal from tl-product-ideas (`propose-shared-capability`) names three. A need of one or two products stays in each product; the product marks a second use as a candidate. Never move a product's code here on your own: an agent that finds a third use reports what can be shared, what stays in each product as a profile, and what moving it affects (products and their migrations, the `.Contracts` and package API, breaking changes and the version, demo data, translations, `init-product` choices), and waits for a yes.

## The client side of a module (ADR-012)

A module's pages are a package too, `@trislabcompany/module-<name>`, built from `packages/` like `framework-ui`. The first are `packages/module-identity` and `packages/module-parties`; Chat and Tickets follow in step 39. Until a module has its package, its pages live in the starters, and the same rules hold there.

- **It exports only its index:** pages and sections, an API client whose types match the module's `.Contracts`, its translation namespace (JSON, `localization.md`), and its routes and sections as values a product mounts. Nothing else is imported from it; a deep import (`@trislabcompany/module-x/src/...`) is a boundary break, as a runtime reference is on the server.
- **It calls `/api` relative to its own origin** with framework-ui's `createApiClient` (through the product's BFF, `security.md`) and never reads, stores or sends a token itself.
- **It hides what the user's permissions don't allow** with framework-ui's `Can` and `useCan` (from `/identity/permissions`); the server still checks every call.
- **It builds its pages from framework-ui's UI kit** (`Button`, `Dialog`, the `Entity*` list and detail parts), so every module looks the same.
- **It imports `@trislabcompany/framework-ui`**, and another module's index only when its own server side depends on that module's `.Contracts`.
- **A product composes the packages** (its routes, and lists such as the webapp's staff sections); a product's own features never import each other either.

Each module package's `src/boundary.test.ts` enforces the imports and that no token is touched; step 42 adds the boundary tests in the starters. A module package also follows `docs/packages.md` (framework-ui as a `file:` link and a peer at the same version).

## Shared cores: a party with profiles (ADR-012)

People and organizations that several modules need live in one party module (the `contacts` capability, the `Parties` module: `modules/parties.md`). Other modules keep only a `PartyId` and read the party through `Parties.Contracts`. What a product or module adds (an employee, a member, a client) is a 1:1 profile table keyed by `PartyId` in its own module: never an extra column in the party table and never inheritance. An issued document keeps its own copy of the party, as InvoiceDocuments does with its customer. Changes travel as `PartyUpdated` and `PartyDeleted` integration events (`eventing.md`). Every shared core with product-specific data follows the same pattern.

## Feature folder layout (VSA)

Each feature is a vertical slice in `Features/v{version}/{Area}/{Feature}/`:

```text
Features/v1/Users/RegisterUser/
├── RegisterUserEndpoint.cs          # minimal API endpoint
├── RegisterUserCommandHandler.cs    # CQRS handler (public sealed)
└── RegisterUserCommandValidator.cs  # FluentValidation
```

Module support folders: `Domain/`, `Data/`, `Services/`, `Events/`, `Authorization/`.

## IModule registration

Each module implements `IModule`, declared via an **assembly-level** `[TrislabModule]` attribute (positional `(Type moduleType, int order = 0)`) — **not** a class-level `[TrislabModule(Order = n)]`:

```csharp
[assembly: TrislabModule(typeof(Trislab.Modules.Identity.IdentityModule), 1)]   // above the namespace

namespace Trislab.Modules.Identity;

public sealed class IdentityModule : IModule
{
    public TenancyModes SupportedTenancyModes => TenancyModes.All;   // required: Multitenant, SingleTenant or All

    public void ConfigureServices(IHostApplicationBuilder builder) { ... }
    public void ConfigureMiddleware(IApplicationBuilder app) { ... }   // optional, runs AFTER UseAuthentication
    public void MapEndpoints(IEndpointRouteBuilder endpoints) { ... }
}
```

**Tenancy modes.** Every module declares `SupportedTenancyModes` (`TenancyModes.All`, or `Multitenant` when it needs the tenant catalog, as Multitenancy and SubscriptionsUsage do). `ModuleLoader.AddModules` throws at start-up, naming the module and `TenancyOptions:Mode`, when a module is registered in a mode it doesn't support. A host that serves both modes passes its assembly list through `ModuleLoader.SelectSupported(mode, assemblies)`. A module that supports single-tenant mode must not reference `Modules.Multitenancy` or its `.Contracts` (`Architecture.Tests` checks it), and must not assume a tenant catalog: read the tenant through `ITenantAccessor`, which both modes fill. Modules never use Finbuckle's types; only the Tenancy building block does. Data is stamped with the tenant in both modes.

`ModuleLoader.AddModules` (`src/BuildingBlocks/Web/Modules/ModuleLoader.cs`) discovers `[TrislabModule]` attributes, orders by `Order` then name, instantiates each, and calls `ConfigureServices`. Endpoints map under `api/v{version:apiVersion}/{module}`.

## ⚠️ The four-place registration footgun

A product adds a module in **four** lists, two in its API host and two in its migrator (the starter's `Program.cs` files). Miss one and it fails *silently*. The test host has the first pair, generated by `scripts/generate-modules.py` from each module's `module.json` into `src/Tests/TestHost/Modules.g.cs` (never edited by hand; `--check` fails when stale):

| Place | File | Symptom if missed |
|---|---|---|
| Mediator `o.Assemblies` (two markers: Contracts type **and** module type) | API host `Program.cs` | Handlers silently undiscovered |
| `moduleAssemblies` array | API host `Program.cs` | Module never loaded |
| Mediator assemblies (same pair) | migrator `Program.cs` | Migrate/seed misses the module |
| module assemblies array | migrator `Program.cs` | Migrate/seed misses the module |

After wiring, the fastest sanity check is: build, hit the endpoint, confirm the handler runs.

## DI & handler conventions

- Mediator handlers: `public sealed`, implement `ICommandHandler<T,TResponse>` / `IQueryHandler<T,TResponse>`, return `ValueTask<T>` (golden rule 5). `ServiceLifetime.Scoped`.
- Validators auto-register via `ModuleLoader` (`AddValidatorsFromAssemblies`). Name them `{Command}Validator`.
- Prefer constructor injection / primary constructors. Watch DI lifetimes: stateful singletons must be thread-safe (use `ConcurrentDictionary` / immutable snapshots).

## Middleware ordering (critical)

In `src/BuildingBlocks/Web/Extensions.cs` (`UseTrislabPlatform`):

1. ExceptionHandler → ResponseCompression
2. **CORS before HTTPS redirect** (so OPTIONS preflight isn't 307-redirected)
3. HttpsRedirection → SecurityHeaders → static files → Routing
4. **`UseAuthentication`**
5. **`UseTrislabLocalization`** — request localization, sits **between `UseAuthentication` and `UseAuthorization`** so the user-locale culture provider (`IUserLocaleSource`) can read `HttpContext.User`
6. **`UseModuleMiddlewares`** — each module's `ConfigureMiddleware`, runs **after** auth
7. RateLimiting → Quotas → `UseAuthorization` → `MapModules`

`app.UseTrislabTenancy()` (Finbuckle `UseMultiTenant()`, from the `Tenancy` building block) runs in `Program.cs` **before** `UseTrislabPlatform`, i.e. **before `UseAuthentication`**. In multi-tenant mode Finbuckle's `ClaimStrategy` authenticates on its own, so authenticated requests resolve by tenant claim and anonymous ones by the `tenant` header; in single-tenant mode the static strategy always resolves the fixed tenant and the quota middleware is not added. `builder.AddTrislabTenancy()` is called first in `Program.cs`, before `AddTrislabPlatform` and `AddModules`. See `modules/multitenancy.md`.

## Static/global state

No global mutable static collections enumerated under concurrency. `Audit` (Auditing module) swaps an immutable `IAuditEnricher[]` atomically; `ModuleLoader` guards with a lock. Follow that pattern if you must hold process-global state.

## Configuration & options

How to add a setting or a secret, step by step: `configuration.md`.

- `appsettings.json` (+ `.Development`) of the test host live in `src/Tests/TestHost/`; a product's are in its host.
- Bind config with the Options pattern: `AddOptions<T>().BindConfiguration(nameof(T))`, section name == type name (e.g. `JwtOptions`, `DatabaseOptions`, `CachingOptions`, `CorsOptions`, `QuotaOptions`, `RateLimitingOptions`; **storage section is `Storage`**, not `StorageOptions`). Add `.ValidateDataAnnotations().ValidateOnStart()` for fail-fast.
- Validate critical options via `IValidatableObject` — `JwtOptions` requires `SigningKey` ≥32 chars for HS256 (an RSA key of ≥2048 bits and a `KeyId` for RS256) and **rejects placeholder strings containing `"replace-with"`**; `DatabaseOptions` rejects empty connection strings.
- **Tenancy mode** is an option, not a platform setting: `TenancyOptions:Mode` (`Multitenant` default, `SingleTenant`) and `TenancyOptions:SingleTenant:{Id,Name,Country,AdminEmail}`, read by `AddTrislabTenancy()` (`docs/architecture.md`). Code that must read the mode before the host is built uses `TenancyOptions.ReadMode(configuration)`; at run time it reads `IOptions<TenancyOptions>`.
- **Platform settings** (`DATABASE_URL`, `REDIS_URL`, `MESSAGING_URL`, `S3_*`, the secrets) are mapped onto the options by a product's host, in the starter (`tl-product-saas`, `Platform/PlatformConfiguration.cs`). No package reads those names; a package reads only its options. The test host reads plain configuration.
- **Fail-fast in every environment** (ADR-016): every options class validates itself at start (`ValidateOnStart()`), and a missing `DatabaseOptions:ConnectionString`, `JwtOptions:SigningKey` or `FrontendOptions:DefaultOrigin` stops the app and names the key, in Development as in Production. A host registers only what it uses (`TrislabPlatformOptions.EnableFrontendOrigins`; `FrontendOptions` also needs https outside Development).
- Platform composition is one call each: `builder.AddTrislabPlatform(o => { o.Enable... })` (DI) and `app.UseTrislabPlatform(...)` (middleware). Feature flags toggle Caching/Jobs/Mailing/Quotas/Sse/Realtime/OpenTelemetry/CORS/Idempotency.
