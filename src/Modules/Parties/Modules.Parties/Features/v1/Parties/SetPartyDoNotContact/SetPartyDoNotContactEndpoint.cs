using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyDoNotContact;

public static class SetPartyDoNotContactEndpoint
{
    internal static RouteHandlerBuilder MapSetPartyDoNotContactEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPut("/{partyId:guid}/do-not-contact",
                async (Guid partyId, SetPartyDoNotContactCommand body, IMediator mediator, CancellationToken ct) =>
                {
                    ArgumentNullException.ThrowIfNull(body);
                    return TypedResults.Ok(await mediator.Send(body with { PartyId = partyId }, ct));
                })
            .WithName("SetPartyDoNotContact")
            .WithSummary("Set or clear do-not-contact")
            .RequirePermission(PartiesPermissions.Parties.Contact);
    }
}
