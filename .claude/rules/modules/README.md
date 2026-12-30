---
paths:
  - "src/Modules/**"
  - "packages/**"
---

# The shape of a module

Every module is built the same way, on the server and in the browser (ADR-012, tl-product-ideas). Use this list when you add a module or change what one offers; the per-module files next to this one hold each module's own quirks. A new module needs three products that use it (`architecture.md`, "the rule of three").

## Server

- [ ] `src/Modules/<Name>/Modules.<Name>` (internal: handlers, domain, data, its own `Migrations/`) and `Modules.<Name>.Contracts` (commands, queries, DTOs, integration events, service interfaces). Only `.Contracts` is referenced by another module (`architecture.md`).
- [ ] `SupportedTenancyModes` declared; single-tenant support unless it needs the tenant catalog (`architecture.md`).
- [ ] Permissions in `.Contracts/Authorization/<Name>Permissions.cs`, registered in the module class; every endpoint `.RequirePermission(...)` or `.AllowAnonymous()` with the reason in a comment (`security.md`, `api-conventions.md`).
- [ ] Settings as an options class, validated at start (`configuration.md`).
- [ ] A meter and an activity source named `Trislab.Modules.<Name>`: the module loader makes them (`ModuleTelemetryRegistry`), the module only uses them (`logging.md`, "Metrics and traces per module"). The module type is `<Name>Module` in the assembly `Trislab.Modules.<Name>`.
- [ ] Changes customers need to see are audited; security events always (`logging.md`, "Audit or log").
- [ ] Translations: one JSON file per language and feature (`localization.md`).
- [ ] People or organizations come from the party module through `PartyId`; the module's own data about them is a profile (`architecture.md`, "Shared cores").
- [ ] Tests (`testing.md`), an entry in `src/Tests/affected-map.json`, registration in the test host (`architecture.md`, the four places), demo data a starter can seed.
- [ ] `src/Modules/<Name>/data-model.md`, drafted in business terms and agreed with the person before the code (ADR-032; `docs/modules.md`, "The data model file"). `Architecture.Tests` fails a module without it.
- [ ] `docs/modules.md` lists it.

## Browser (from step 38b; until then the pages live in the starters)

- [ ] `packages/module-<name>` published as `@trislabcompany/module-<name>`, exporting only its index: pages, sections, an API client typed like `.Contracts`, the translation namespace, routes and sections as values.
- [ ] Calls `/api` on its own origin, never handles a token, hides what the user's permissions don't allow.
- [ ] Imports only `framework-ui`, and another module's index only when its server side depends on that module's `.Contracts`.
