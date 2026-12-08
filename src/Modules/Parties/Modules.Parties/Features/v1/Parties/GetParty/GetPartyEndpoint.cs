using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.GetParty;

public static class GetPartyEndpoint
{
    internal static RouteHandlerBuilder MapGetPartyEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("/{partyId:guid}",
                (Guid partyId, IMediator mediator, CancellationToken ct) =>
                    mediator.Send(new GetPartyQuery(partyId), ct))
            .WithName("GetParty")
            .WithSummary("Get a party")
            .RequirePermission(PartiesPermissions.Parties.View);
    }
}
