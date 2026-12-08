using Asp.Versioning;
using Trislab.Framework.Eventing;
using Trislab.Framework.Persistence;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Framework.Web.Modules;
using Trislab.Framework.Web.Realtime;
using Trislab.Modules.Files.Contracts;
using Trislab.Modules.SubscriptionsUsage.Contracts.Limits;

[assembly: TrislabModule(typeof(TestHost.TestModule), 900)]

namespace TestHost;

/// <summary>
/// The one small module of the test host. It gives the framework's tests what they used to take from the
/// samples, and nothing else:
/// <list type="bullet">
/// <item>a tenant-scoped entity with its own DbContext and schema (<see cref="TestItem"/>), for the eventing, outbox and storage tests;</item>
/// <item>file access policies for two owner types (<see cref="TestItemFileAccessPolicy"/>, and <see cref="TestDocumentFileAccessPolicy"/>, whose reads are per file);</item>
/// <item>a publisher of <c>UserNotificationRequestedIntegrationEvent</c> (<c>POST /api/v1/test/notifications</c>);</item>
/// <item>a channel membership for the realtime hub (<see cref="TestChannelMembership"/>, <c>/api/v1/test/channels</c>);</item>
/// <item>a profile keyed by <c>PartyId</c> (<see cref="TestPartyProfile"/>, <c>/api/v1/test/party-profiles</c>): the pattern a module follows to add its own data to a party;</item>
/// <item>three usage meters, a hard counter, an extra-usage counter and a gauge, with endpoints that use them (<see cref="TestUsageEndpoints"/>).</item>
/// </list>
/// </summary>
internal sealed class TestModule : IModule
{
    public TenancyModes SupportedTenancyModes => TenancyModes.All;

    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddTrislabDbContext<TestDbContext>(TestDbContext.Schema);
        builder.Services.AddScoped<IDbInitializer, TestDbInitializer>();

        builder.Services.AddScoped<IFileAccessPolicy, TestItemFileAccessPolicy>();
        builder.Services.AddScoped<IFileAccessPolicy, TestDocumentFileAccessPolicy>();
        builder.Services.AddIntegrationEventHandlers(typeof(TestModule).Assembly);

        // One in-memory membership serves the hub's two lookups.
        builder.Services.AddSingleton<TestChannelMembership>();
        builder.Services.AddSingleton<IChannelMembershipChecker>(sp => sp.GetRequiredService<TestChannelMembership>());
        builder.Services.AddSingleton<IUserChannelLookup>(sp => sp.GetRequiredService<TestChannelMembership>());

        builder.Services.AddSingleton<IUsageMeter, TestPagesMeter>();
        builder.Services.AddSingleton<IUsageMeter, TestExtraMeter>();
        builder.Services.AddScoped<IUsageMeter, TestItemsMeter>();
    }

    public void ConfigureMiddleware(IApplicationBuilder app)
    {
        // No middleware.
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var versionSet = endpoints.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1))
            .ReportApiVersions()
            .Build();

        var group = endpoints
            .MapGroup("api/v{version:apiVersion}/test")
            .WithTags("Test")
            .WithApiVersionSet(versionSet)
            .RequireAuthorization();

        group.MapTestChannelEndpoints();
        group.MapTestNotificationEndpoint();
        group.MapTestUsageEndpoints();
        group.MapTestPartyProfileEndpoints();
    }
}
