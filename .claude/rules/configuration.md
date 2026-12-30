---
paths:
  - "src/**/*.cs"
  - "src/**/appsettings*.json"
---

# Configuration and secrets

How a setting or a secret is added, named, defaulted and checked (ADR-016, tl-product-ideas). The options pattern itself is in `architecture.md`, "Configuration & options".

## Add a setting or a secret

1. **Options.** The package reads only its options class (`XxxOptions`, section name = type name), never a platform name such as `DATABASE_URL`: the product's host maps those (`AGENTS.md`, "Platform contract").
2. **Validate at start in every environment.** `.ValidateDataAnnotations().ValidateOnStart()`, or `IValidatableObject` for rules across fields. A missing required value stops the app and names the key. Never validate only in Production. A host registers only the options it uses, so a tool such as a migrator never needs a placeholder value: a feature a host does not use is switched off in `TrislabPlatformOptions` (`EnableFrontendOrigins = false` for a host that sends no links, `security.md`), not left unvalidated. "Validated" means `ValidateOnStart()` and at least one `IValidateOptions<T>` (`ValidateDataAnnotations()`, `Validate(...)` or a validator class): `ValidateOnStart()` alone checks nothing.
3. **Default once.** A safe default goes in the options class or the test host's `appsettings.json`; environments differ only through environment variables. Never a per-environment file for a deployed environment.
4. **Name it.** Platform settings are `UPPER_SNAKE` environment variables mapped by the host; product and package settings are `Section__Key`.
5. **Secrets** (keys, passwords, connection strings, client secrets) are never in a committed file, except local Development values marked as such. In Azure they are Key Vault references the app reads through its managed identity; the product's stamp names them.
6. **Docs and manifest.** The setting goes in the README or `docs/` of the package that reads it, and in the app's settings manifest (`config-manifest.json` in a starter: one entry per setting with its key, type, default, whether it is required and secret, who sets it and in which environments; `docs/configuration.md` is generated from it). The framework ships the checks, `Trislab.Framework.Testing` (`ConfigManifest`, `ConfigManifestChecks`): the manifest against the registered options, options validated at start, required settings of an environment, and Development-only values. The order is: manifest, options, validation, stamp. `ConfigManifestChecks.SettingsHaveDescriptions` fails on a setting with no description. `ConfigManifestChecks.DocsTableMatchesManifest(manifest, "docs/configuration.md", "api")` fails when the table between `<!-- config-manifest:start api -->` and `<!-- config-manifest:end api -->` is not the one `ConfigManifest.ToMarkdownTable()` renders (one name per app, so a doc can hold several tables); run the test with `UPDATE_CONFIG_DOCS=1` (or pass `update: true`) to rewrite the table (line endings kept); pass the docs path built from the repository root, never relative to `bin/` and never edit it by hand. Text outside the markers, such as the platform's variables, stays hand-written.

## Tests

`src/Tests/Framework.Tests/Web/OptionsDefaultsTests.cs` pins the defaults. A new option with a rule gets a test that the rule refuses a bad value. `Integration.Tests` fails on an options class of the framework that is registered without `ValidateOnStart()` or without a validator: `OptionsValidationAtStartTests` on the test host, `ConditionalOptionsValidationTests` on the paths the test host does not enable (RabbitMQ, S3 storage, the BFF, Turnstile), with a guard that scans the sources for every `AddOptions<XxxOptions>` and fails on one that no test covers. A new conditionally registered options class needs a path in `Paths()` there. Options set with `services.Configure<T>(...)` or built inside a module are only found when they are registered through `AddOptions<T>`. A product's tests run `ConfigManifestChecks.DevelopmentValuesStayInDevelopment` over its host folder: no settings file for a deployed environment, and no value for a secret or required key in `appsettings.json`. `Trislab.Framework.Testing` has its own tests in `Framework.Tests/Testing/`.
