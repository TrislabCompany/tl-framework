using Asp.Versioning;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Trislab.Framework.Persistence;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Framework.Web.Modules;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Features.v1.Parties.CreateParty;
using Trislab.Modules.Parties.Features.v1.Parties.DeleteParty;
using Trislab.Modules.Parties.Features.v1.Parties.FindPartyDuplicates;
using Trislab.Modules.Parties.Features.v1.Parties.GetParties;
using Trislab.Modules.Parties.Features.v1.Parties.GetPartiesSettings;
using Trislab.Modules.Parties.Features.v1.Parties.GetParty;
using Trislab.Modules.Parties.Features.v1.Parties.SetPartyUser;
using Trislab.Modules.Parties.Features.v1.Parties.SetPartyDoNotContact;
using Trislab.Modules.Parties.Features.v1.Parties.SetPartyMarketing;
using Trislab.Modules.Parties.Features.v1.Parties.UpdateParty;
using Trislab.Modules.Parties.Services;

[assembly: TrislabModule(typeof(Trislab.Modules.Parties.PartiesModule), 510)]

namespace Trislab.Modules.Parties;

/// <summary>
/// The register of the people and organizations a tenant deals with (ADR-012). Other modules keep only a
/// <c>PartyId</c> and read the party through <see cref="IPartyReader"/>; what they know about a party is a 1:1
/// profile keyed by <c>PartyId</c> in their own tables. Loads before the modules that depend on it.
/// </summary>
public sealed class PartiesModule : IModule
{
    /// <summary>Works with and without a tenant catalog; data is stamped with the tenant in both modes.</summary>
    public TenancyModes SupportedTenancyModes => TenancyModes.All;

    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        PermissionConstants.Register(PartiesPermissions.All);

        builder.Services.AddOptions<PartiesOptions>()
            .BindConfiguration(nameof(PartiesOptions))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        builder.Services.AddTrislabDbContext<PartiesDbContext>(PartiesDbContext.Schema);
        builder.Services.AddScoped<IDbInitializer, PartiesDbInitializer>();

        builder.Services.AddScoped<PartyChangeUnit>();
        builder.Services.AddScoped<IPartyReader, PartyReader>();

        builder.Services.AddHealthChecks()
            .AddDbContextCheck<PartiesDbContext>(
                name: "db:parties",
                failureStatus: HealthStatus.Unhealthy);
    }

    public void ConfigureMiddleware(IApplicationBuilder app)
    {
        // No custom middleware needed
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var versionSet = endpoints.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1))
            .ReportApiVersions()
            .Build();

        var group = endpoints
            .MapGroup("api/v{version:apiVersion}/parties")
            .WithTags("Parties")
            .WithApiVersionSet(versionSet)
            .RequireAuthorization();

        // The literals are registered before the id routes.
        group.MapGetPartiesSettingsEndpoint();
        group.MapFindPartyDuplicatesEndpoint();
        group.MapGetPartiesEndpoint();
        group.MapCreatePartyEndpoint();
        group.MapGetPartyEndpoint();
        group.MapUpdatePartyEndpoint();
        group.MapDeletePartyEndpoint();
        group.MapSetPartyMarketingEndpoint();
        group.MapSetPartyDoNotContactEndpoint();
        group.MapSetPartyUserEndpoint();
    }
}
