# Modules

The modules of the API, what each does, and how to add or delete one. `.claude/rules/modules/` has the detail of each module, written for coding agents and just as useful to people.

## 1. The modules

Each module is a folder in `src/Modules/` with two projects: `Modules.<Name>`, its runtime, and `Modules.<Name>.Contracts`, the only part other modules may use: commands, queries, DTOs and integration events. Its endpoints are under `/api/v1/<module>`, and its tables in a schema of its own. It ships its own migrations, in `Migrations/` of the runtime project, and keeps its migrations history in its schema, so a product that leaves the module out gets none of its tables. Each module is packed as `Trislab.Modules.<Name>` and `Trislab.Modules.<Name>.Contracts` ([packages.md](packages.md)).

The samples Catalog, Tickets and Chat show how a module is built. They are not part of the framework: they live in `tl-product-saas`, which owns them.

| Module | What it does | Keep it? |
| --- | --- | --- |
| Identity | Sign-in with JWTs, global users with a membership per tenant, roles, permissions, groups, sessions, impersonation, two-factor sign-in | Yes: every other module relies on it |
| Multitenancy | The tenant catalog, sign-up and a tenant's provisioning, activation and plan, its theme, and the tenant-expiry e-mails. Multi-tenant mode only | Yes, in a multi-tenant product: it is multi-tenant through it |
| Auditing | An append-only audit trail: entity changes, security events, exceptions and HTTP activity | Recommended |
| Files | Uploads and downloads with presigned URLs, used by Catalog's images, Chat's attachments and the users' avatars. A module's records get attachments with no table of their own: it registers an `IFileAccessPolicy` for its owner type, lists a record's files with `GET /api/v1/files?ownerType=&ownerId=`, and shows them with `Attachments` from `framework-ui` | While a module uses files |
| SubscriptionsUsage | How a product charges its own tenants: plans, subscriptions, the limits of the things a product counts ([section 8](#8-usage-limits)), usage, wallets and the monthly usage invoice, marked paid by hand (there is no payment provider). Its routes, permissions and `billing` schema keep the old name. Multi-tenant mode only | When the product bills its tenants |
| Parties | The register of the people and organizations a tenant deals with: a natural or a legal person with contact data, search and duplicate warnings, source, legal basis and marketing status, do-not-contact. Other modules keep a `PartyId` and read the party through `Parties.Contracts`; what they know about it is their own 1:1 profile keyed by `PartyId` (ADR-012). Both tenancy modes | When the product deals with people or companies, and for InvoiceDocuments |
| InvoiceDocuments | The documents a tenant issues to its own customers: customers (a profile on a party) and items, quotes, pro formas, invoices, credit notes and advance invoices, numbering that never changes, a PDF, e-mail, marked paid by hand, an export for the accountant. It holds no law: each country's rules come from a rule pack the product installs ([section 6](#6-country-rule-packs)). Both tenancy modes | When the product's tenants invoice their own customers |
| Notifications | Each user's in-app inbox, pushed live over SignalR. Any module adds to it by publishing `UserNotificationRequestedIntegrationEvent` | Optional |
| Translations | Texts a product changes without a release, by language, namespace and key, for the API's messages and the front ends alike. Global, cached in HybridCache, served to the front ends with an ETag, managed by the product admin (`.claude/rules/localization.md`) | Optional |
| Webhooks | A tenant's outgoing webhooks, signed and retried | Optional |

The building blocks in `src/BuildingBlocks` are not modules: every module depends on them, so a change to one is tested against every module it touches.

Every module works in multi-tenant mode. All of them also work in single-tenant mode except Multitenancy and SubscriptionsUsage, which need a tenant catalog ([section 5](#5-tenancy-modes)).

## 2. Add a module

**When.** A module is added here when three products need it, or when a proposal from tl-product-ideas names three (the rule of three). A need of one or two products stays in each product. Every module has the same shape: the runtime and `.Contracts` projects on the server, and from step 38b a client package `@trislabcompany/module-<name>` that exports only its index, calls `/api` on its own origin and never handles a token. People and organizations come from one party module; a module's own data about them is a 1:1 profile keyed by `PartyId`. The checklist is `.claude/rules/modules/README.md`, the rules `.claude/rules/architecture.md`.

`.agents/skills/add-module/SKILL.md` is the step-by-step recipe. In short:

1. Create `src/Modules/<Name>/Modules.<Name>` and `Modules.<Name>.Contracts`, with a class that implements `IModule` (declare `SupportedTenancyModes`, [section 5](#5-tenancy-modes)) and the attribute `[assembly: TrislabModule(typeof(<Name>Module), <order>)]`, and write `src/Modules/<Name>/module.json`: its module type and the Mediator types (a Contracts type and the module type). A missing Mediator type leaves its handlers silently undiscovered.
2. Run `python3 scripts/generate-modules.py`. It writes the test host's registration (`src/Tests/TestHost/Modules.g.cs`: the Mediator assemblies and `moduleAssemblies`), its project references (`Modules.g.props`) and the `/Modules/` folders of `src/App.slnx` from the module folders, so adding a module edits only its own folder and two modules added in parallel do not conflict. `scripts/generate-modules.py --check` fails when one of them is stale. A product does the four registrations in its own API host and migrator, in the starter.
3. Add `src/Tests/<Name>.Tests` to `src/App.slnx` and the module to `src/Tests/affected-map.json`.
4. Register its `DbContext` with its schema, `AddTrislabDbContext<<Name>DbContext>(<Name>DbContext.Schema)`, and add its first migration, `Baseline`, into `Migrations/` of the runtime project ([architecture.md](architecture.md#3-migrations)).
5. Add `src/Tests/<Name>.Tests`.

## 3. Delete a module

1. Delete its folder, then run `python3 scripts/generate-modules.py`: it drops the module from the test host's registration, references and `src/App.slnx`. A product removes it from its own host and migrator.
2. Delete `src/Modules/<Name>` (its migrations go with it) and `src/Tests/<Name>.Tests`, and remove the tests project from `src/App.slnx`.
3. Run `dotnet test src/App.slnx`. A module that another one still uses fails the build, through the other's reference to its `.Contracts`.

Deleting a module leaves its tables in an existing database: a later migration in another module doesn't touch them. Drop them by hand, or start the Environment's database empty.

## 4. What `Architecture.Tests` enforces

`src/Tests/Architecture.Tests` runs with every `dotnet test`, so `ci / ci` fails when a change breaks one of these rules:

| Area | Rules |
| --- | --- |
| Module boundaries | A module depends on another only through its `.Contracts` (project references and assembly references); no module depends on a host; no cycles between modules or projects; no two modules own one schema; no module names another module's schema in its SQL ([module boundary checks](#module-boundary-checks-in-a-product)) |
| Contracts | No `DbContext`, repository, EF Core, FluentValidation or Hangfire types, and no dependency on any module's runtime |
| Building blocks | They depend on no module and no host, in their own layering; `Core` depends on neither ASP.NET Core nor EF Core |
| Features | Each feature is in a versioned folder (`Features/v1/…`); a version never depends on a newer one; commands and queries are records or sealed |
| Handlers and validators | Every command handler, and every query handler with paging, has a validator for its command or query |
| Endpoints | Static classes in the feature's namespace, with a `Map` method, a name that follows the convention, and no business logic |
| Domain | Domain types depend on no infrastructure or persistence; domain events are sealed; value objects are immutable; an aggregate refers to another only by its ID |
| Tenant isolation | Every entity of a module's `DbContext` is filtered by tenant, or marked global with `IGlobalEntity` |
| Hosts | The test host (`src/Tests/TestHost`) doesn't reach into a module's features or data |

| Data model | Every module has a `data-model.md` in its folder ([the data model file](#the-data-model-file)); today's modules without one are on `src/Tests/Architecture.Tests/data-model-allowlist.txt`, which only shrinks |
| Tenancy modes | Every module declares at least one mode; only Multitenancy and SubscriptionsUsage are multi-tenant only; a module that supports single-tenant mode doesn't reference the Multitenancy module or its contracts; the module loader refuses an unsupported module |

### Module boundary checks in a product

The module boundary rules ship in the package `Trislab.Framework.Testing` (`ModuleBoundaryChecks`, ADR-012), so a product enforces them on its own modules and on the framework modules it references. Reference the package from the product's architecture test project (never from the host), reference every module's runtime project there (directly or through another project, so its DLL is in the test output folder), and add one test class. `DiscoverModules` throws when it finds fewer modules than `minimumCount` (default 1), so a wrong prefix or a missing reference never passes on nothing:

```csharp
using System.Reflection;
using Trislab.Framework.Testing;

public sealed class ModuleBoundaryTests
{
    private static readonly IReadOnlyList<Assembly> Modules = ModuleBoundaryChecks.DiscoverModules(minimumCount: 3); // "Trislab.Modules.*.dll", no .Contracts or .Tests; throws when fewer are found

    [Fact] public void Modules_Use_Other_Modules_Only_Through_Their_Contracts() => ModuleBoundaryChecks.AssertModulesUseOnlyContracts(Modules);
    [Fact] public void No_Module_Queries_Another_Modules_Schema() => ModuleBoundaryChecks.AssertModulesDoNotQueryOtherSchemas(Modules);
}
```

- **Country packs:** a pack or other extension of a module is a module of its own and goes through its parent's Contracts too; a reference to the parent's runtime assembly is a problem.
- **Naming:** a module is the assembly `Trislab.Modules.<Name>` with its `Trislab.Modules.<Name>.Contracts`. A product with another prefix passes it (`DiscoverModules("Acme.Modules.")`, `AssertModulesUseOnlyContracts(Modules, "Acme.Modules.")`).
- **Schema:** a module owns the schema in the `public const string Schema` (or `SchemaName`) of its `DbContext`, as the add-module skill creates it. A module with a `DbContext` and no such constant fails (it would own nothing the checks can protect). `AssertModulesDoNotQueryOtherSchemas` also fails when two modules own one schema, and when a module's code has a string literal that names another module's schema as `schema.table` right after a SQL keyword (`FROM`, `JOIN`, `INTO`, `UPDATE ... SET`, `TABLE`, `REFERENCES`) or as `"schema"."table"`. A text that only looks like that is passed as `allowedLiterals`.
- **Other entry points:** `ModulesUseOnlyContracts`, `ModulesWithDbContextOwnASchema`, `ModulesOwnDistinctSchemas`, `ModulesDoNotQueryOtherSchemas` and `All` return the problems as a list instead of throwing; `OwnedSchemas` returns the schemas per module.
- **Limits:** the checks read the compiled assemblies. A schema named only as a bare `schema:` argument in a migration is not found; the Contracts rule (a module has no reference to another module's tables) stops the usual way in.

Read `.claude/rules/architecture.md` before you change a rule; it explains why each one is there.

### The data model file

ADR-032: the data model is agreed before the build. Every module has `src/Modules/<Name>/data-model.md` (next to its two projects), written in business terms, drafted before the code and built after the person's yes (step 0 of the `add-module` and `add-entity` skills). Sections:

- `## Entities`: one `###` per entity, with a table of its fields: shared name, kind of value, meaning, required or not.
- `## Demo data`: the sample rows a starter seeds.
- Optional: `## Open questions`, `## Decisions`.

Field names are the shared ones in [field-names.md](field-names.md); a module reuses a name that exists and adds a new one there. A country pack is described in its parent's file.

`ModuleDataModelChecks` of the package `Trislab.Framework.Testing` fails a module without the file or without the two required sections, so a product enforces it on its own modules too (pass only the modules of the product's solution, their folder root, and its own allow-list when it has one):

```csharp
[Fact] public void Every_Module_Has_A_Data_Model() => ModuleDataModelChecks.AssertModulesHaveDataModel(Modules, "src/Modules");
```

The framework's own modules lack the file today. They are on `src/Tests/Architecture.Tests/data-model-allowlist.txt`, one name per line. The list only shrinks: a module gets its file, and leaves the list, in the pull request of its next change. A listed module that has its file, or an entry that names no module, fails. A new module is never added to it.

## 5. Tenancy modes

A host runs in one tenancy mode, `TenancyOptions:Mode` ([architecture.md](architecture.md#2-tenancy-mode)): `Multitenant` (the default) or `SingleTenant`. Every module declares in code which it supports:

```csharp
public TenancyModes SupportedTenancyModes => TenancyModes.All;          // works in both modes
public TenancyModes SupportedTenancyModes => TenancyModes.Multitenant;  // needs a tenant catalog
```

- `ModuleLoader.AddModules` refuses a module registered in a mode it doesn't support, and names the module and the setting in the message.
- A host that serves both modes, such as the test host (`src/Tests/TestHost`) and a product's migrator, lists every module and passes the list through `ModuleLoader.SelectSupported(mode, assemblies)`, which drops the ones the mode doesn't support. A single-tenant app lists only the modules it uses.
- A module's code and tests are the same in both modes: data is stamped with the tenant either way. Write tests that need a tenant catalog (tenant isolation, sign-up) for multi-tenant mode only.
- Integration tests run on the test host (`src/Tests/TestHost`: every framework module plus a tiny test module, no product code). Write the class once as an abstract base on `TrislabWebApplicationFactory`, and add a derived class for each mode (`FooTests` on the multi-tenant host, `FooTestsInSingleTenantMode` on `SingleTenantWebApplicationFactory`), as `NotificationsEndpointTests` does. `dotnet test` then runs the module in every mode it declares.
- A module that needs another's events only in one mode owns the handler itself: the tenant-expiry e-mails are sent by Multitenancy (through the Mailing building block), so Notifications has no reference to Multitenancy.

## 6. Country rule packs

InvoiceDocuments holds no law. Every legal decision is asked of a rule pack, one per country, behind `IInvoiceDocumentsRulePack` in `Modules.InvoiceDocuments.Contracts` (`RulePack/`):

| The pack decides | Method |
| --- | --- |
| The tax rate and the note printed with it, for each line | `DecideTax` |
| Whether the content is complete enough to issue | `Validate` (a list of violations; empty means yes) |
| The numbering series of a document, and how the number is written | `SeriesKey`, `FormatNumber` |
| The default due date | `DefaultDueDate` |
| The extra text printed above and below the lines | `GetLayoutAdditions` |
| How long an issued document must be kept | `RetentionYears` |

A pack is its own package (`Trislab.Modules.InvoiceDocuments.Si` for Slovenia, [section 7](#7-the-slovenian-pack)) that references the Contracts project and registers `services.AddSingleton<IInvoiceDocumentsRulePack, MyPack>()`. The pack that applies is the one whose `CountryCode` matches the country in the tenant's business details (the issuer profile). A tenant with no business details, or whose country has no installed pack, cannot create a document. The module's own integration tests use a made-up country, `ZZ` (`TestInvoiceRulePack`). `.claude/rules/modules/invoice-documents.md` has the rest.

## 7. The Slovenian pack

`Trislab.Modules.InvoiceDocuments.Si` (`src/Modules/InvoiceDocuments/Modules.InvoiceDocuments.Si`) is the rule pack for tenants whose country is `SI`. A product that serves Slovenian tenants references the package and calls `services.AddInvoiceDocumentsSi()` next to the module's registration. It is released with the framework's one version, but holds only law, so a change in the law is a change in this package.

| Rule | What the pack does |
| --- | --- |
| VAT rates | Tax codes `S` (22 %), `R1` (9.5 %) and `R2` (5 %), looked up by the date of the document (`SiVat`) |
| Zero rate | `Z`: no VAT, with a note |
| Reverse charge | `RC`: no VAT, the note "Obrnjena davčna obveznost", and the customer's VAT number is required |
| Exemption | `E:<legal reference>`, for example `E:42. člen ZDDV-1`: no VAT, the reference in the note |
| Not registered for VAT | An issuer whose tax number has no `SI` prefix charges no VAT whatever the code, and the note cites article 94(1) ZDDV-1 |
| Required content | The issuer's name, address and valid tax number, the customer's name and address, a valid Slovenian tax number of a Slovenian customer, the reference of a credit note; a quote or a pro forma invoice needs less |
| Tax number | Eight digits, modulus 11 check digit; the VAT number is `SI` and the tax number |
| Numbering | A series per type and year, `PON`, `PRE`, `RAC`, `DOB`, `AVA`, for example `RAC-2026-00001` |
| Printed text | The taxable amount and the VAT for each rate, each legal note once, "Dobropis k računu št. ..." on a credit note, and a note on a pro forma invoice |
| Retention | 10 years (ZDDV-1, article 86). Real-estate invoices are 20 years: the core asks for one number, so a product that issues them reads `SlovenianRulePack.RetentionYearsRealEstate` |

The per-tenant settings are the tenant's business details (the country and the tax number with or without `SI`) and the tax code of each item or line; the pack has no setting of its own. The rates, their dates and the notes are data in `SiVat.cs`; they are to be reviewed with an accountant before a product goes live.

Not in the pack yet: the UPN QR code on the PDF and the eSLOG export (they need a place in the core to draw a code and to add an export format), and sending through an e-route provider or Peppol (P2).

## 8. Usage limits

A product limits what a tenant uses by plan: members, items, storage, AI pages. The framework doesn't know these things, so a product declares each one as a **meter** in `Modules.SubscriptionsUsage.Contracts.Limits`, and root sets each plan's limit per meter.

- **A counter** (`IUsageMeter`) adds up within the period, such as AI pages read this month. The product calls `IUsageLimits.ConsumeAsync("ai-pages", pages)` when the work is done. The period is the calendar month (UTC) until each tenant gets its own billing period.
- **A gauge** (`IUsageGauge`) is what exists right now, such as members. The product counts it itself in `GetCurrentAsync`, and calls `IUsageLimits.EnsureWithinLimitAsync("members")` before adding one.
- **Mode.** A `HardLimit` meter refuses the action at the limit with a 409 and a localized message (`Billing.LimitReached`). An `ExtraUsage` meter is never refused: the units above the limit are extra usage at the plan's unit price.
- **Which limit applies:** the limit the tenant's plan sets for the meter, else the meter's `DefaultLimit`, with `null` meaning unlimited. The tenant's plan is its active subscription's plan, else the plan named on the tenant. The root tenant is never limited. Choose a safe `DefaultLimit`: it is what a plan without a limit gives away.
- **Concurrency.** A counter changes only through one atomic upsert, so concurrent calls never pass a hard limit, and a refused call counts nothing. A gauge is checked before the action; two adds at the same moment can both pass a check, which a product that can't allow it guards with its own lock.

Declare a meter in the product's module, in a multi-tenant product (SubscriptionsUsage is multi-tenant only):

```csharp
internal sealed class AiPagesMeter : IUsageMeter
{
    public string Key => "ai-pages";
    public string Name => "AI pages";
    public UsageLimitMode Mode => UsageLimitMode.ExtraUsage;
    public long? DefaultLimit => 50;
}

builder.Services.AddSingleton<IUsageMeter, AiPagesMeter>();   // a gauge with scoped dependencies: AddScoped
```

| Endpoint | Who | What |
| --- | --- | --- |
| `GET /api/v1/billing/meters` | root (`Billing.Manage`) | The declared meters, for the plan editor |
| `PUT /api/v1/billing/plans/{planId}/limits` | root (`Billing.Manage`) | Replaces a plan's limits; a meter left out uses its default. An undeclared meter is a 400 |
| `GET /api/v1/billing/limits/me` | the tenant (`Billing.View`) | Each meter with the tenant's usage, limit and, for extra usage, the unit price |

`GET /api/v1/billing/plans` returns each plan's `limits`. The test host declares three meters (`src/Tests/TestHost/Module/TestUsageMeters.cs`), and `UsageLimitsTests` covers each kind, the plan's override, concurrency and root.
