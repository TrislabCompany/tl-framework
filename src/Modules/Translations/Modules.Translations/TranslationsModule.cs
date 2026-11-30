using Asp.Versioning;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Trislab.Framework.Core.Localization;
using Trislab.Framework.Persistence;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Framework.Web.Modules;
using Trislab.Modules.Translations.Contracts.Authorization;
using Trislab.Modules.Translations.Data;
using Trislab.Modules.Translations.Features.v1.DeleteTranslationOverride;
using Trislab.Modules.Translations.Features.v1.GetTranslationOverrides;
using Trislab.Modules.Translations.Features.v1.ListTranslationOverrides;
using Trislab.Modules.Translations.Features.v1.SetTranslationOverride;
using Trislab.Modules.Translations.Services;

namespace Trislab.Modules.Translations;

/// <summary>
/// Translations module: the product's translation overrides, texts it changes without a release, for
/// the back end's catalogs and the front ends' namespaces alike. Without this module every text comes
/// from its catalog file. The overrides are global (the same for every tenant), cached in HybridCache,
/// served to the front ends with an ETag, and managed by the root operator only.
/// </summary>
public sealed class TranslationsModule : IModule
{
    /// <summary>Works with and without a tenant catalog: the overrides belong to the product, not to a tenant.</summary>
    public TenancyModes SupportedTenancyModes => TenancyModes.All;

    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        PermissionConstants.Register(TranslationPermissions.All);

        builder.Services.AddTrislabDbContext<TranslationsDbContext>(TranslationsDbContext.Schema);
        builder.Services.AddScoped<IDbInitializer, TranslationsDbInitializer>();
        builder.Services.AddValidatorsFromAssembly(typeof(TranslationsModule).Assembly);

        builder.Services.TryAddSingleton(TimeProvider.System);
        // Needs HybridCache: the host enables caching (AddTrislabPlatform with EnableCaching = true).
        builder.Services.AddSingleton<TranslationOverrideStore>();
        builder.Services.AddHostedService<TranslationOverridesWarmup>();
        builder.Services.Replace(ServiceDescriptor.Singleton<ITranslationOverrides>(sp => sp.GetRequiredService<TranslationOverrideStore>()));

        builder.Services.AddHealthChecks().AddDbContextCheck<TranslationsDbContext>(
            name: "db:translations",
            failureStatus: HealthStatus.Unhealthy);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var versionSet = endpoints.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1))
            .ReportApiVersions()
            .Build();

        var group = endpoints.MapGroup("api/v{version:apiVersion}/translations")
            .WithTags("Translations")
            .WithApiVersionSet(versionSet)
            .RequireAuthorization();

        group.MapGetTranslationOverridesEndpoint();      // GET    /overrides?lng=&ns=   (anonymous)
        group.MapListTranslationOverridesEndpoint();     // GET    /overrides/all        (root)
        group.MapSetTranslationOverrideEndpoint();       // PUT    /overrides            (root)
        group.MapDeleteTranslationOverrideEndpoint();    // DELETE /overrides/{id}       (root)
    }
}
