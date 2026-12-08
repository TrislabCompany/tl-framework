using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.UpdateParty;

public static class UpdatePartyEndpoint
{
    internal static RouteHandlerBuilder MapUpdatePartyEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPut("/{partyId:guid}",
                async (Guid partyId, UpdatePartyCommand body, IMediator mediator, CancellationToken ct) =>
                {
                    ArgumentNullException.ThrowIfNull(body);
                    return TypedResults.Ok(await mediator.Send(body with { PartyId = partyId }, ct));
                })
            .WithName("UpdateParty")
            .WithSummary("Update a party")
            .RequirePermission(PartiesPermissions.Parties.Update);
    }
}
