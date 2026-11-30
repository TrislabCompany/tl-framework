using Trislab.Framework.Shared.Multitenancy;
using Asp.Versioning;
using Trislab.Framework.Persistence;
using Trislab.Framework.Web.Modules;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Auditing.Features.v1.GetAuditById;
using Trislab.Modules.Auditing.Features.v1.GetAudits;
using Trislab.Modules.Auditing.Features.v1.GetMyAudits;
using Trislab.Modules.Auditing.Features.v1.GetAuditsByCorrelation;
using Trislab.Modules.Auditing.Features.v1.GetAuditsByTrace;
using Trislab.Modules.Auditing.Features.v1.GetAuditSummary;
using Trislab.Modules.Auditing.Features.v1.GetExceptionAudits;
using Trislab.Modules.Auditing.Features.v1.GetSecurityAudits;
using Trislab.Modules.Auditing.Persistence;
using Hangfire;
using Hangfire.Common;
using Trislab.Framework.Jobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace Trislab.Modules.Auditing;

public class AuditingModule : IModule
{
    /// <summary>Works with and without a tenant catalog; data is stamped with the tenant in both modes.</summary>
    public TenancyModes SupportedTenancyModes => TenancyModes.All;

    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        Trislab.Framework.Shared.Constants.PermissionConstants.Register(
            Trislab.Modules.Auditing.Contracts.Authorization.AuditingPermissions.All);

        var httpOpts = builder.Configuration.GetSection("Auditing").Get<AuditHttpOptions>() ?? new AuditHttpOptions();
        builder.Services.AddSingleton(httpOpts);

        var retentionOpts = builder.Configuration.GetSection("Auditing:Retention").Get<AuditRetentionOptions>() ?? new AuditRetentionOptions();
        builder.Services.AddSingleton(retentionOpts);
        builder.Services.AddTransient<AuditRetentionJob>();
        // Schedule the retention purge when the host starts (never while it is built, see AddJobsOnStart).
        // Registering unconditionally is safe: the job is a no-op when AuditRetentionOptions.Enabled is false.
        builder.Services.AddJobsOnStart(services =>
            services.GetService<IRecurringJobManager>()?.AddOrUpdate(
                "auditing-retention",
                Job.FromExpression<AuditRetentionJob>(j => j.RunAsync(CancellationToken.None)),
                services.GetRequiredService<AuditRetentionOptions>().Cron,
                new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc }));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<IAuditClient, DefaultAuditClient>();
        builder.Services.AddScoped<ISecurityAudit, SecurityAudit>();
        builder.Services.AddTrislabDbContext<AuditDbContext>(AuditDbContext.Schema);
        builder.Services.AddScoped<IDbInitializer, AuditDbInitializer>();
        builder.Services.AddSingleton<IAuditSerializer, SystemTextJsonAuditSerializer>();
        builder.Services.AddHealthChecks()
            .AddDbContextCheck<AuditDbContext>(
                name: "db:auditing",
                failureStatus: HealthStatus.Unhealthy);

        // Enrichers used by Audit.Configure (scoped, run on request thread)
        builder.Services.AddScoped<IAuditMaskingService, JsonMaskingService>();
        builder.Services.AddHostedService<AuditingConfigurator>();
        builder.Services.AddScoped<IAuditScope, HttpAuditScope>();

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ChannelAuditPublisher>();
        builder.Services.AddSingleton<IAuditPublisher>(sp => sp.GetRequiredService<ChannelAuditPublisher>());
        builder.Services.AddScoped<ISaveChangesInterceptor, AuditingSaveChangesInterceptor>();

        builder.Services.AddSingleton<IAuditSink, SqlAuditSink>();
        builder.Services.AddSingleton<IAuditDlqSink, FileAuditDlqSink>();
        builder.Services.AddHostedService<AuditBackgroundWorker>();

        // Every OpenAPI document (one per API version) types AuditTag as the number the API writes.
        builder.Services.ConfigureAll<Microsoft.AspNetCore.OpenApi.OpenApiOptions>(
            options => options.AddSchemaTransformer<Infrastructure.OpenApi.NumericEnumSchemaTransformer>());
    }

    public void ConfigureMiddleware(IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<AuditHttpMiddleware>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var apiVersionSet = endpoints.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1))
            .ReportApiVersions()
            .Build();

        var group = endpoints
            .MapGroup("api/v{version:apiVersion}/audits")
            .WithTags("Audits")
            .WithApiVersionSet(apiVersionSet);

        group.MapGetAuditsEndpoint();
        group.MapGetMyAuditsEndpoint();
        group.MapGetAuditByIdEndpoint();
        group.MapGetAuditsByCorrelationEndpoint();
        group.MapGetAuditsByTraceEndpoint();
        group.MapGetSecurityAuditsEndpoint();
        group.MapGetExceptionAuditsEndpoint();
        group.MapGetAuditSummaryEndpoint();
    }
}