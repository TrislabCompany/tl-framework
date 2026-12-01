---
paths:
  - "src/**/*.cs"
  - "src/**/appsettings*.json"
---

# Configuration and secrets

How a setting or a secret is added, named, defaulted and checked (D-47, tl-product-ideas). The options pattern itself is in `architecture.md`, "Configuration & options".

## Add a setting or a secret

1. **Options.** The package reads only its options class (`XxxOptions`, section name = type name), never a platform name such as `DATABASE_URL`: the product's host maps those (`AGENTS.md`, "Platform contract").
2. **Validate at start in every environment.** `.ValidateDataAnnotations().ValidateOnStart()`, or `IValidatableObject` for rules across fields. A missing required value stops the app and names the key. A host registers only the options it uses, so a tool such as a migrator never needs a placeholder value. `FrontendOptions` is the one deliberate exception (`security.md`).
3. **Default once.** A safe default goes in the options class or the test host's `appsettings.json`; environments differ only through environment variables. Never a per-environment file for a deployed environment.
4. **Name it.** Platform settings are `UPPER_SNAKE` environment variables mapped by the host; product and package settings are `Section__Key`.
5. **Secrets** (keys, passwords, connection strings, client secrets) are never in a committed file, except local Development values marked as such. In Azure they are Key Vault references the app reads through its managed identity; the product's stamp names them.
6. **Docs.** The setting goes in the README or `docs/` of the package that reads it, and in the starters' settings manifest (from step 38c: one manifest per app, checked against the options and against the stamp; `docs/configuration.md` is generated from it).

## Tests

`src/Tests/Framework.Tests/Web/OptionsDefaultsTests.cs` pins the defaults. A new option with a rule gets a test that the rule refuses a bad value. From step 38c, a test refuses Development-only values outside Development.
