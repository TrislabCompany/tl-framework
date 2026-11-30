---
paths:
  - "src/BuildingBlocks/Jobs/**"
  - "src/**/*Job*.cs"
---

# Background jobs (Hangfire)

`src/BuildingBlocks/Jobs/`. Read before enqueuing or scheduling work.

## Fire-and-forget / scheduled — `IJobService`

Inject `IJobService` (`Jobs/Services/IJobService.cs`) and use it. Never Hangfire's statics (`BackgroundJob`, `RecurringJob`, `JobStorage.Current`, `GlobalConfiguration`): they belong to whichever host configured Hangfire last. The storage, the activator (`TrislabJobActivator`) and the filters are per-host DI singletons; inject `JobStorage`, `IBackgroundJobClient` or `IRecurringJobManager` when you need them. `JobsDependencyInjectionTests` (Architecture.Tests) fails on a static.

```csharp
jobService.Enqueue<PurgeJob>(j => j.RunAsync(tenantId, CancellationToken.None));    // default queue
jobService.Enqueue<PurgeJob>("email", j => j.RunAsync(tenantId, CancellationToken.None));
jobService.Schedule(() => DoLater(), TimeSpan.FromMinutes(5));
```

Queues: `default`, `email` (5 workers, 30s poll). Storage auto-selected from `DatabaseOptions.Provider` (Postgres/MSSQL).

**A job's arguments are stored in clear** in the job tables, and shown in the dashboard, until the job expires. Pass ids, never secrets, tokens or message bodies.

## E-mail in the background — `IBackgroundMailer`

Queue e-mail with `IBackgroundMailer.Enqueue(request)` (`Jobs/Mail/`), never `jobService.Enqueue(() => mailService.SendAsync(request, …))`. The queue encrypts the message with ASP.NET Data Protection (purpose `Trislab.Framework.Mailing.Queue.v1`) and runs `SendQueuedMailJob` on the `email` queue, so invitation, reset and confirmation links never sit readable in the job store. The key ring is the host's: Redis when caching is configured, which every replica shares. `QueuedMailTests` (Architecture.Tests) fails on a send inside a job expression.

## Recurring jobs — `IRecurringJobManager`

`IJobService` has **no** recurring API. Register recurring jobs, and a job queued once per start, in the module's `ConfigureServices` with `AddJobsOnStart` (`Jobs/JobsOnStart.cs`), which runs them when the host starts; always `TimeZoneInfo.Utc`:

```csharp
builder.Services.AddJobsOnStart(services =>
    services.GetService<IRecurringJobManager>()?.AddOrUpdate<PurgeOrphanedFilesJob>("files:purge-orphaned",
        j => j.RunAsync(CancellationToken.None), Cron.Hourly(), new() { TimeZone = TimeZoneInfo.Utc }));
```

Never in `MapEndpoints`: registering reaches the job store, and a host that is only built must not, such as the one `dotnet-getdocument` builds with no database to write the OpenAPI document. `JobsRegisteredOnStartTests` (Architecture.Tests) fails on a job service or a Hangfire static in a `MapEndpoints` body; it reads only that body, so keep job registration out of the helpers and middleware it calls too.

The registrations run in a hosted service (`JobsOnStartService`), before the app takes requests, in the order the modules registered them. One that throws stops the host from starting, as a throw in `MapEndpoints` used to; so a registration throws only when the job store is unusable, never for a reason the app can live with.

Examples in the tree: `PurgeOrphanedFiles`/`PurgeDeletedFiles` (Files), `MonthlyInvoiceJob` (SubscriptionsUsage), `AuditRetentionJob` (Auditing), `WebhookDispatchJob` (Webhooks).

## Dashboard & config

`/jobs` (default), behind `HangfireOptions.UserName`/`Password` basic auth — both `[Required]`, password `[MinLength(12)]`, so **startup fails in non-dev if unset**.

`UseTrislabJobDashboard` maps Hangfire's dashboard middleware itself and creates it, with the job storage, on the first `/jobs` request (`JobDashboardTests`). Keep it that way, not `UseHangfireDashboard`: that resolves the storage while the pipeline is built, and a host that is only built must not reach the database.

## Gotchas

- Jobs run on the server with **no HTTP/tenant context** — set the tenant inside the job (`using var tenantUse = tenants.Use(tenant);`, `ITenantAccessor`), then create a fresh scope and resolve the tenant-filtered DbContext from it; `Use` restores the previous tenant when disposed, so a job can walk every tenant in turn. A job enqueued from a request carries that request's tenant; in single-tenant mode a job with no tenant parameter (a recurring job) runs in the fixed tenant (`TrislabJobActivator` falls back to `ISingleTenantProvider`).
- A product's migrator registers `NoOpJobService` whose methods **throw** — surfaces any accidental enqueue during migration. Don't enqueue from migration/seed paths.
- A job class is a normal DI-resolved type (scope-per-job via `TrislabJobActivator`); inject what you need.
