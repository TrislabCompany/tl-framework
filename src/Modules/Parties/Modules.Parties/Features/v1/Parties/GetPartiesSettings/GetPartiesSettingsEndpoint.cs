using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.GetPartiesSettings;

public static class GetPartiesSettingsEndpoint
{
    internal static RouteHandlerBuilder MapGetPartiesSettingsEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("/settings",
                (IMediator mediator, CancellationToken ct) => mediator.Send(new GetPartiesSettingsQuery(), ct))
            .WithName("GetPartiesSettings")
            .WithSummary("What this product has switched on for its parties")
            .RequirePermission(PartiesPermissions.Parties.View);
    }
}
