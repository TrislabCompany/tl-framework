using Trislab.Framework.Shared.Multitenancy;
using Asp.Versioning;
using FluentValidation;
using Trislab.Framework.Eventing;
using Trislab.Framework.Jobs.Services;
using Trislab.Framework.Persistence;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Web.Modules;
using Trislab.Modules.Files.Authorization;
using Trislab.Modules.Files.Contracts;
using Trislab.Modules.Files.Contracts.Authorization;
using Trislab.Modules.Files.Data;
using Trislab.Modules.Files.Features.v1.ChangeVisibility;
using Trislab.Modules.Files.Features.v1.DeleteFile;
using Trislab.Modules.Files.Features.v1.FinalizeUpload;
using Trislab.Modules.Files.Features.v1.GetFileDownloadUrl;
using Trislab.Modules.Files.Features.v1.GetFileMetadata;
using Trislab.Modules.Files.Features.v1.ListMyFiles;
using Trislab.Modules.Files.Features.v1.ListOwnerFiles;
using Trislab.Modules.Files.Features.v1.ListSharedFiles;
using Trislab.Modules.Files.Features.v1.ListTrashedFiles;
using Trislab.Modules.Files.Features.v1.RequestUploadUrl;
using Trislab.Modules.Files.Features.v1.RestoreFile;
using Trislab.Modules.Files.Jobs;
using Trislab.Modules.Files.Services;
using Hangfire;
using Trislab.Framework.Jobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

[assembly: TrislabModule(typeof(Trislab.Modules.Files.FilesModule), 350)]

namespace Trislab.Modules.Files;

/// <summary>
/// Files module: presigned-URL file lifecycle (upload, finalize, serve, delete) shared across the
/// kit's owning features (Catalog product images, Ticket attachments, My Files, avatars, tenant
/// logos). Module order 350 places it between Auditing (300) and Webhooks (400); owning modules
/// (Catalog=600, Tickets=700) load later and register their <see cref="IFileAccessPolicy"/>
/// implementations during their own ConfigureServices.
/// </summary>
public sealed class FilesModule : IModule
{
    /// <summary>Works with and without a tenant catalog; data is stamped with the tenant in both modes.</summary>
    public TenancyModes SupportedTenancyModes => TenancyModes.All;

    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // The purges and the upgrade step reach Hangfire when the host starts, never while it is built (AddJobsOnStart).
        builder.Services.AddJobsOnStart(services =>
        {
            var jobManager = services.GetService<IRecurringJobManager>();
            if (jobManager is not null)
            {
                jobManager.AddOrUpdate<PurgeOrphanedFilesJob>(
                    "files-purge-orphans",
                    j => j.RunAsync(CancellationToken.None),
                    "0 * * * *", // hourly
                    new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

                jobManager.AddOrUpdate<PurgeDeletedFilesJob>(
                    "files-purge-deleted",
                    j => j.RunAsync(CancellationToken.None),
                    "30 3 * * *", // daily 03:30 UTC
                    new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
            }

            // One-shot upgrade step (#1410): public files uploaded before visibility lived in the key are
            // moved under public/, which is all bucket policies let anonymous readers see. Enqueued on every
            // start: it is idempotent, reads a partial index that is empty once nothing is left to move, and
            // per-file row locks make overlapping runs (several instances, retries) safe.
            using var scope = services.CreateScope();
            scope.ServiceProvider.GetService<IJobService>()?
                .Enqueue<MigrateLegacyPublicFileKeysJob>(j => j.RunAsync(CancellationToken.None));
        });

        PermissionConstants.Register(FilesPermissions.All);

        builder.Services.AddOptions<FilesOptions>().Bind(builder.Configuration.GetSection("Files"))
            .ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddTrislabDbContext<FilesDbContext>(FilesDbContext.Schema);
        builder.Services.AddScoped<IDbInitializer, FilesDbInitializer>();

        builder.Services.AddScoped<FileAccessPolicyRegistry>();
        builder.Services.AddScoped<FileStorageRelocator>();
        builder.Services.AddTransient<MigrateLegacyPublicFileKeysJob>();
        // DeleteSupersededObjectHandler: durable removal of objects left behind by a storage move.
        builder.Services.AddIntegrationEventHandlers(typeof(FilesModule).Assembly);
        builder.Services.AddSingleton<IFileScanner, NoOpFileScanner>();
        builder.Services.AddValidatorsFromAssembly(typeof(FilesModule).Assembly);

        // Default uploader-only policies for the built-in OwnerTypes. Owning modules register their
        // own policies for additional OwnerTypes via services.AddFileAccessPolicy<TPolicy>().
        builder.Services.AddScoped<IFileAccessPolicy>(_ => new DefaultUploaderOnlyPolicy("MyFiles"));
        builder.Services.AddScoped<IFileAccessPolicy>(_ => new DefaultUploaderOnlyPolicy("User"));

        builder.Services.AddHealthChecks().AddDbContextCheck<FilesDbContext>(
            name: "db:files",
            failureStatus: HealthStatus.Unhealthy);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var versionSet = endpoints.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1))
            .ReportApiVersions()
            .Build();

        var group = endpoints.MapGroup("api/v{version:apiVersion}/files")
            .WithTags("Files")
            .WithApiVersionSet(versionSet)
            .RequireAuthorization();

        // Literal routes first so they win over the /{id:guid} catch-all (matches the Catalog
        // pattern for /trash etc.).
        group.MapListOwnerFilesEndpoint();           // GET   ?ownerType=&ownerId=
        group.MapRequestUploadUrlEndpoint();         // POST  /upload-url
        group.MapListMyFilesEndpoint();              // GET   /mine
        group.MapListSharedFilesEndpoint();          // GET   /shared
        group.MapListTrashedFilesEndpoint();         // GET   /trash
        group.MapRestoreFileEndpoint();              // POST  /{id}/restore  (literal verb path)

        group.MapFinalizeUploadEndpoint();           // POST  /{id}/finalize
        group.MapGetFileDownloadUrlEndpoint();       // GET   /{id}/url
        group.MapChangeFileVisibilityEndpoint();     // PATCH /{id}/visibility
        group.MapGetFileMetadataEndpoint();          // GET   /{id}
        group.MapDeleteFileEndpoint();               // DELETE /{id}

    }
}
