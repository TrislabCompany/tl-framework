---
paths:
  - "src/**/*.cs"
---

# Logging & observability

`src/BuildingBlocks/Web/Observability/`. Read before adding logs, traces, or metrics.

Checked by: `CA2254` (template must be constant) through `AnalysisMode=AllEnabledByDefault`; `LogContractTests` (JSON fields, no e-mail, IP or phone in a line), `PersonalDataRedactorTests`, `ModuleTelemetryTests` and `ModuleTelemetryHostTests` (a meter and a trace source per module), `BffClientErrorsTests` (the front-end error endpoint). `CA1848` is off, so `[LoggerMessage]` on hot paths and the levels are review only. The logs are what support reads during an incident: write each line for the person who has only the logs and a trace id.

## Structured logging only

**No string interpolation in log messages.** Use message templates with named placeholders, or `[LoggerMessage]` source-gen for hot paths.

```csharp
// good
_logger.LogInformation("Cleaned up {Count} expired sessions for tenant {TenantId}", count, tenantId);
// also good (hot path) — see OutboxDispatcher, InMemoryEventBus, AppHub
[LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} dead-lettered")]
private partial void LogDeadLettered(Guid messageId);
// NEVER
_logger.LogInformation($"Cleaned up {count} sessions");   // breaks structured logging + analyzers
```

Build runs with `TreatWarningsAsErrors` — interpolated log calls won't even compile clean under analysis.

## Levels

| Level | Use |
|---|---|
| `Critical` | The app can't serve at all (no database at startup) |
| `Error` | A person must act: an operation failed and won't be retried, a dependency is broken |
| `Warning` | Degraded but handled: a retry, a fallback, a dead-lettered message, input rejected at a boundary |
| `Information` | A lifecycle or business event, once per meaningful step (tenant created, invoice issued, job finished with its count), never once per item in a loop |
| `Debug`, `Trace` | Detail for a developer; off outside `local` |

- Log an exception once, where it is handled, with the exception object as the first argument: `_logger.LogError(ex, "Invoice {InvoiceId} failed to send", id)`. The global handler logs unhandled ones; don't log and rethrow.
- Health probes and static files write no `Information` line.
- Every line answers *what happened, to which thing*: put the ids (`{TenantId}`, `{InvoiceId}`, `{MessageId}`) in the template, PascalCase.

## Never logged

Secrets, tokens, keys, connection strings, passwords; request and response bodies; e-mail addresses, names, phone numbers, IP addresses. Log the id instead (`{UserId}`, not `{Email}`). The token carries no e-mail, so nothing can add one by accident (ADR-015). When in doubt, leave it out: a missing field costs a query, a leaked one is a data-protection incident.

**The redaction policy is the safety net, not the rule** (`PersonalDataRedactor` in `Core/Common`, applied by `AddTrislabLogging`): a property named like personal data (`Email`, `UserEmail`, `Phone`, `IpAddress`, `FirstName`, `DisplayName`, `Password`, `Token`, `ConnectionString`) has its value replaced with `[redacted]`, and an e-mail address inside any text (a value, a path, an exception message) with `[email]`, and the user and password of an address (`https://user:pw@host`) with `[redacted]@`. The same applies to a metric tag or a span tag: **a meter or trace tag never holds an e-mail, a name or an address** (`PersonalDataTraceProcessor` enforces it on every span before an exporter sees it: `client.address` and the peer address are dropped, a query string keeps its parameter names and loses its values, a fragment is cut, a tag named like personal data is dropped, and an e-mail, bearer token or JWT in a text tag is replaced; a metric tag is the code's own rule, pinned for Identity) (`IdentityMetrics` had a `user.email` tag; it has none now). A new personal-data name goes in `PersonalDataRedactor` with a test.

## The log contract in deployed environments (ADR-017)

Every deployed environment writes JSON lines to the console, which the platform collects. `AddTrislabLogging` owns the console sink: **JSON lines** (Serilog's rendered compact format: `@t`, `@m`, `@l` unless Information, `@x`, `@tr`, `@sp` and one field per property) when the platform sets `PLATFORM_ENVIRONMENT`, readable text otherwise (a developer's machine). Each line carries:

| Field | From |
|---|---|
| `Environment` | `PLATFORM_ENVIRONMENT`; `local` when it is not set |
| `Stamp` | `PLATFORM_STAMP`; left out when it is not set |
| `Tenant`, `UserId` | the signed-in user's token (`HttpRequestContextEnricher`), never the e-mail |
| `TraceId` | the current `Activity`, also in a job or an outbox handler |

- **`AddTrislabLogging` is the only registration a host needs:** it adds the HTTP context accessor its enricher reads (`LogContractTests` build a host with nothing else and log inside a request).
- **A host does not configure the console.** It lists no `Console` sink under `Serilog:WriteTo` (every line would be written twice); its `Serilog` section only sets levels, enrichers and other sinks.
- The whole console line goes through the redaction policy, so an e-mail in an exception message is replaced too. The OTLP log export sits behind `ExceptionRedactingSink`, which replaces an exception whose text holds an e-mail or a secret with one that carries the redacted text, keeping the original type in its message ("System.InvalidOperationException: ...") and in the property `exception.original_type`; its properties are redacted by the same enricher.

## Metrics and traces per module (ADR-017)

Every module has a `Meter` and an `ActivitySource` named `Trislab.Modules.<Name>`, where `<Name>` is the module type's name without `Module` (`IdentityModule` is `Identity`, in the assembly `Trislab.Modules.Identity`; `ModuleTelemetryTests` pins both). **The module loader makes and registers them** (`ModuleLoader.AddModules` registers `ModuleTelemetryRegistry`; `AddTrislabOpenTelemetry` listens to exactly its names): a module never lists its meter in `OpenTelemetryOptions` or in a host's config, and never calls `AddMeter` or `AddSource` itself.

- Get it with `registry.Get("Invoices")` (inject `ModuleTelemetryRegistry`): `.Meter` for the module's counters, `.ActivitySource` for its spans, `.CountOperation("invoice.issued", "ok")` for the standard counter `tl.module.operations` (tags `operation`, `outcome`). Every module's meter also reports `tl.module.up` (1 while loaded), so each shows in the dashboard from the first scrape.
- A module that creates its meter by hand (a static `Meter`, or `IMeterFactory`) names it `Trislab.Modules.<Name>` too, with a `MeterName` constant; `ModuleTelemetryTests` fails on any other name.
- A module counts what it does (documents issued, messages sent, jobs run), tagged by tenant where that is safe. Instrument names are `tl.<module>.<what>` in lower case; a counter's tags are a few ids or enums, never a user, an e-mail or an address.

## Audit or log (ADR-017)

- **Audit** (`modules/auditing.md`): who changed what, for the customer, readable in the app and kept as the product's retention says. Every security event is audited; so is every change a tenant admin needs to account for.
- **Log:** what the system did, for running it. A log line is never the only record of a change a customer may ask about.
- **Front-end errors** reach the logs through the product's BFF, never from the browser straight to a log store: `POST /bff/client-errors` (`BffClientErrors`, in `MapTrislabBff`). It needs the `X-CSRF` header (403 without), takes `application/json` only (415), reads at most `Bff:ClientErrors:MaxBodyBytes` (8192; 413 beyond it, also without a `Content-Length`), and is rate limited per client address and in total (`PerClientPerMinute` 10, `TotalPerMinute` 300; 429 with `Retry-After`). **It is anonymous on purpose:** a page that fails before sign-in is worth knowing about; the limits and the small body are what keep that safe. The body is `{ message (required, 1000 characters), stack, componentStack (4000), source (error-boundary, window-error, unhandled-rejection, api-call, other), route (200, the path only: query and fragment are cut), appVersion (50) }`. A report cannot forge a log line (a one-line field loses its line breaks), an e-mail address is replaced, and the BFF logs one `Warning` with the app's name (`Bff:App`) (the trace id and the redaction come with `AddTrislabLogging`, which the BFF host calls) and answers 204. A stack's line breaks become ` | `, a token, a JWT and a query secret are replaced like an address, and a report with nested or invalid JSON is a 400. The rate limit keys on the connection's address: the BFF host must run forwarded headers behind a proxy, or every user shares one window. The browser's address is only the key of the rate limit's window and is never logged. `BffClientErrorsTests` pin it. **The browser's side** is `@trislabcompany/framework-ui`: `installClientErrorReporting({ appVersion })` once at start-up (hooks `error` and `unhandledrejection`), and `ClientErrorBoundary` or `reportRenderError(reporter)` as an existing boundary's `onError` for render errors. It posts only the fields above with `X-CSRF`, cuts them to the limits, strips the query and fragment from the route, sends one report per distinct error and at most 10 per page load, sends nothing when disabled or under a test runner, and swallows its own failures (no loop).

## Serilog

`AddTrislabLogging()` reads the `Serilog` config section (levels, enrichers, other sinks; the console is the framework's, above), attaches `HttpRequestContextEnricher` (adds `RequestMethod`/`RequestPath`/`UserAgent` + `UserId`/`Tenant` when authenticated), the trace id, the environment and stamp, and the redaction enricher (always last), overrides Microsoft/EF/Hangfire/Finbuckle to higher levels, and excludes the `ExceptionHandlerMiddleware` source (the global handler logs exceptions itself — don't double-log).

## Correlation

The trace id is the correlation id. It comes from the W3C `traceparent` header when the caller sends one, is returned in every ProblemDetails as `traceId`, and is what a user quotes to support. A background job or outbox message started by a request keeps it.

`X-Correlation-ID` request header (falls back to `HttpContext.TraceIdentifier`), surfaced in every ProblemDetails and pushed to the Serilog `LogContext`. `CurrentUserMiddleware` tags the current `Activity` with `tl.user_id` / `tl.tenant_id` / `tl.correlation_id`.

## OpenTelemetry

`AddTrislabOpenTelemetry()` no-ops unless `OpenTelemetryOptions.Enabled`. Metrics + traces for AspNetCore/HttpClient/Npgsql/EFCore/Redis/Runtime, plus the caching and eventing meters, every module's meter and source, and Mediator pipeline spans (`MediatorTracingBehavior`). A module's meter and source come from the loader (above); only a building block's own (`CachingTelemetry`, `Trislab.Eventing`) is added in the extension, and an extra one by hand goes in `OpenTelemetryOptions:Metrics:MeterNames`.

**OTLP export is auto-detected.** It turns on when **either** `Exporter.Otlp.Enabled=true` **or** the `OTEL_EXPORTER_OTLP_ENDPOINT` env var is present. Under .NET Aspire that env var is injected automatically, so traces/metrics flow to the Aspire dashboard with no config change (the SDK reads endpoint + protocol from the standard `OTEL_EXPORTER_OTLP_*` env vars; the config `Endpoint`/`Protocol` are only used when no env var is set — e.g. a local collector at `http://localhost:4317`). Plain `dotnet run` with no collector and `Enabled=false` exports nothing.

**Logs ride the same OTLP detection.** Serilog owns the logging pipeline and does not forward to other `ILogger` providers, so the OTel SDK's log exporter can't see Serilog events — instead `AddTrislabLogging` adds a `Serilog.Sinks.OpenTelemetry` sink under the same auto-detect rule (global `Enabled` + env-var-or-config endpoint). It also parses `OTEL_EXPORTER_OTLP_HEADERS` (the Aspire dashboard's OTLP receiver requires its `x-otlp-api-key`; the SDK reads this for traces/metrics, the Serilog sink does not) and stamps `service.name` = `OTEL_SERVICE_NAME ?? ApplicationName` so logs group under the same dashboard resource as the spans. Both `AddTrislabOpenTelemetry` and the Serilog sink resolve the name that way: under an orchestrator that injects `OTEL_SERVICE_NAME` (Aspire sets it to the resource name, e.g. `tl-starter-api`) the process adopts that identity; hardcoding the entry-assembly name (`App.Api`) instead would de-correlate the telemetry and list the process twice in the dashboard. Plain `dotnet run` with no env var falls back to `ApplicationName`.
