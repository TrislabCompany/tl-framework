using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.DeleteParty;

public static class DeletePartyEndpoint
{
    internal static RouteHandlerBuilder MapDeletePartyEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapDelete("/{partyId:guid}",
                async (Guid partyId, IMediator mediator, CancellationToken ct) =>
                    TypedResults.Ok(await mediator.Send(new DeletePartyCommand(partyId), ct)))
            .WithName("DeleteParty")
            .WithSummary("Delete a party and tell the modules that hold a profile for it")
            .RequirePermission(PartiesPermissions.Parties.Delete);
    }
}
