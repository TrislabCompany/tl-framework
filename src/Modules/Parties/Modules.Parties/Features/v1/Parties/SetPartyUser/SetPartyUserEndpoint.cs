using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyUser;

public static class SetPartyUserEndpoint
{
    internal static RouteHandlerBuilder MapSetPartyUserEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPut("/{partyId:guid}/user",
                async (Guid partyId, SetPartyUserCommand body, IMediator mediator, CancellationToken ct) =>
                {
                    ArgumentNullException.ThrowIfNull(body);
                    return TypedResults.Ok(await mediator.Send(body with { PartyId = partyId }, ct));
                })
            .WithName("SetPartyUser")
            .WithSummary("Link a party to a user account, or unlink it")
            .RequirePermission(PartiesPermissions.Parties.Link);
    }
}
