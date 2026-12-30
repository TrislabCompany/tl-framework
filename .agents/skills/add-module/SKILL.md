---
name: add-module
description: Create a new module (bounded context) — runtime + Contracts projects, IModule, DbContext, permissions, migrations, and the four registration sites. Use when adding a distinct business domain. For a feature in an existing module, use add-feature.
argument-hint: "[ModuleName]"
---

# Add Module

High-ceremony. The part people get wrong is **registration — a module must be wired in FOUR places**
(see Step 6). Architecture rules: `.claude/rules/architecture.md`.

## Is it really a new module?

A new module has its own domain entities and is a distinct bounded context. An operation in an existing domain is a feature: use `add-feature` instead.

## Step 0 — Data model first (ADR-032)

Before any code, draft `src/Modules/{Name}/data-model.md` in business terms (sections in `docs/modules.md`, "The data model file"): the entities, and for each field its shared name, kind of value, meaning, whether it is required, and the demo data. Use the shared field names (`docs/field-names.md`) and reuse a name that already exists. Ask the person only what is unclear, then show the draft and build after a yes. `Architecture.Tests` fails a module without the file. Never add a new module to `data-model-allowlist.txt`.

## Projects

```text
src/Modules/{Name}/
├── Modules.{Name}/            ← runtime (internal): Domain/, Data/, Features/v1/, {Name}Module.cs
└── Modules.{Name}.Contracts/  ← public API: v1/ (commands/queries), Dtos/, Authorization/, Events/
```

**Copy an existing module's two `.csproj` files** (e.g. `Modules.Catalog`) and rename — don't hand-write
project references. The runtime project references its Contracts project + the BuildingBlocks it needs;
the Contracts project references `Mediator` + shared contracts.

## Step 1 — `[TrislabModule]` is an ASSEMBLY attribute (not class-level)

In `{Name}Module.cs`, above the namespace:

```csharp
[assembly: TrislabModule(typeof(Trislab.Modules.{Name}.{Name}Module), 900)]   // (Type, order)

namespace Trislab.Modules.{Name};

public sealed class {Name}Module : IModule
{
    // Required: TenancyModes.All, or Multitenant when the module needs the tenant catalog.
    public TenancyModes SupportedTenancyModes => TenancyModes.All;

    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        PermissionConstants.Register({Name}Permissions.All);
        builder.Services.AddTrislabDbContext<{Name}DbContext>();
        builder.Services.AddScoped<IDbInitializer, {Name}DbInitializer>();

        // Only if the module HANDLES integration events:
        // builder.Services.AddIntegrationEventHandlers(typeof({Name}Module).Assembly);
        //
        // Publishing needs no registration at all — the outbox is framework-owned
        // (host calls AddEventingCore once). Inject IOutboxWriter and publish.
        // Never register a per-module outbox store; see .agents/rules/eventing.md.

        builder.Services.AddHealthChecks()
            .AddDbContextCheck<{Name}DbContext>(name: "db:{name}");
    }

    public void ConfigureMiddleware(IApplicationBuilder app) { }   // optional, runs after auth

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var versionSet = endpoints.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
        var group = endpoints.MapGroup("api/v{version:apiVersion}/{name}")
            .WithTags("{Name}").WithApiVersionSet(versionSet).RequireAuthorization();
        // group.MapCreate{Entity}Endpoint();  …
    }
}
```

`Order` controls load sequence (Auditing 300, Files 350, Webhooks 400, SubscriptionsUsage 500, InvoiceDocuments 520, Catalog 600, Tickets 700, Notifications 750, Chat 800). If your module consumes another's events, load after it.

## Step 2 — Permissions (Contracts/Authorization)

`{Name}Permissions` with nested resource classes and an `All` collection registered via `PermissionConstants.Register({Name}Permissions.All)`. Mirror the shape of `CatalogPermissions`.

## Step 3 — DbContext (extends `BaseDbContext`)

```csharp
public sealed class {Name}DbContext : BaseDbContext
{
    public const string Schema = "{name}";

    public {Name}DbContext(
        ITenantAccessor tenants,
        DbContextOptions<{Name}DbContext> options,
        IOptions<DatabaseOptions> settings,
        IHostEnvironment environment)
        : base(tenants, options, settings, environment) { }

    public DbSet<{Entity}> {Entities} => Set<{Entity}>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof({Name}DbContext).Assembly);
        base.OnModelCreating(modelBuilder);   // MUST be last — applies tenant + soft-delete filters
    }
}
```

## Step 3b — Localization catalog (module-owned messages)

Every client-visible message the module throws or validates lives in its own JSON catalog, so the
module ships localized from its first feature. Mirror `Modules.Tickets/Localization/`:

```csharp
// src/Modules/{Name}/Modules.{Name}/Localization/{Name}Resources.cs
namespace Trislab.Modules.{Name}.Localization;

/// <summary>Marker type binding <c>IStringLocalizer&lt;{Name}Resources&gt;</c> to the {Name} JSON catalog.</summary>
public sealed class {Name}Resources;
```

- `Localization/en-US/{Name}Resources.json` and `Localization/sl-SI/{Name}Resources.json`: a flat JSON
  object of key and text in each language, every key in both. Start both as `{}`.
- `src/Directory.Build.props` embeds every `Localization/{culture}/*.json` as `i18n/{culture}/{file}`, and
  the localizer finds a catalog by its marker's short name, so keep the file name equal to the marker's
  class name; no `<EmbeddedResource>` item is needed.
- A catalog file holds at most 300 keys (`CatalogParityTests`); split a bigger one by feature into a
  catalog with its own marker.
- Add `S2094` to the runtime csproj's `<NoWarn>` (the marker is an empty class on purpose).
- No per-module registration: `AddTrislabLocalization` in the host serves every catalog.

Throws use `.Localized<{Name}Resources>("{Name}.Case", args)` and validators inject
`IStringLocalizer<{Name}Resources>` (see **add-feature**). Once the module is referenced from
the test host (Step 4), `Architecture.Tests` picks the catalog up on its own: `CatalogParityTests`
checks the sl-SI file against the en-US one and `LocalizedKeyReferenceTests` fails on any key the
code uses that the catalog lacks, which also catches a wrong file name. Rules: `.agents/rules/localization.md`.

## Step 4 — Solution + project references

```bash
dotnet sln src/App.slnx add src/Modules/{Name}/Modules.{Name}/Modules.{Name}.csproj
dotnet sln src/App.slnx add src/Modules/{Name}/Modules.{Name}.Contracts/Modules.{Name}.Contracts.csproj
```

The solution folders and the test host's project references are generated: write `src/Modules/{Name}/module.json` (`moduleType`, and `mediator`: a Contracts type and the module type), then run `python3 scripts/generate-modules.py` (Step 6). A product adds the same reference to its own API host and migrator (`tl-product-saas`).

## Step 5 — Migrations

The module ships its own migrations. Register its context with its schema, `AddTrislabDbContext<{Name}DbContext>({Name}DbContext.Schema)`, so its history table lives there; then create its first migration, named `Baseline`, into `Migrations/` of the runtime project (see **create-migration**, `--project src/Modules/{Name}/Modules.{Name} --output-dir Migrations`).

## Step 6 — ⚠️ Register in ALL FOUR places (the footgun)

In the test host these are generated, not edited: `module.json` holds the pair and `python3 scripts/generate-modules.py` writes `Modules.g.cs`, `Modules.g.props` and the `/Modules/` folders of `App.slnx` (the provisioning pass reads the list). After a merge of `main`, run it again; `--check` fails when a file is stale. A product makes the edits in **both** its API host's `Program.cs` **and** its migrator's `Program.cs`:

1. Mediator `o.Assemblies` — add **two** markers: a Contracts type (e.g. `typeof(Trislab.Modules.{Name}.Contracts.{Name}ContractsMarker)`) **and** the module type (`typeof({Name}Module)`).
2. `moduleAssemblies` array — add `typeof({Name}Module).Assembly`.

Miss the Mediator marker → handlers silently undiscovered. Miss the assembly entry → module never loads. Miss the migrator pair → migrate/seed skips the module.

## Step 7 — Verify

```bash
dotnet build src/App.slnx                  # 0 warnings
dotnet test src/Tests/Architecture.Tests           # boundary (ModuleBoundaryTests) + tenant-isolation rules must pass
dotnet test src/App.slnx
```

Add both projects to `"areas"` in `src/Tests/affected-map.json`, with the `Integration.Tests` areas that test them (a new area folder is named there too, and added to one group of `"shards"`); `AffectedMapTests` fails otherwise.

Then call one endpoint and confirm its handler runs: a missing Mediator marker compiles but leaves the handler undiscovered. Finish with the `architecture-guard` subagent.

## Checklist

- [ ] `data-model.md` agreed with the person before the code (Step 0)
- [ ] Two projects (copied csproj), `module.json` written and `python3 scripts/generate-modules.py` run (`.slnx` and test host generated; + Migrations)
- [ ] Both projects in `src/Tests/affected-map.json` with their integration-test areas
- [ ] `[assembly: TrislabModule(typeof({Name}Module), order)]` (assembly-level, positional)
- [ ] `IModule`: `SupportedTenancyModes`, `AddTrislabDbContext<T>()`, `PermissionConstants.Register`, version-set group, eventing trio if needed
- [ ] `{Name}DbContext : BaseDbContext`, 4-arg ctor, `base.OnModelCreating` last
- [ ] `{Name}Permissions` in Contracts/Authorization
- [ ] `Localization/{Name}Resources.cs` marker + `en-US/{Name}Resources.json` and `sl-SI/{Name}Resources.json`, `S2094` in `<NoWarn>`
- [ ] Migrations folder + initial migration (`--context {Name}DbContext`)
- [ ] **Registered in all four places** (test host × Mediator + moduleAssemblies; a product repeats it in its API host and migrator)
- [ ] Build + Architecture.Tests green
