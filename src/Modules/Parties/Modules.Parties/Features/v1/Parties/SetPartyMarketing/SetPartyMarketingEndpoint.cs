using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyMarketing;

public static class SetPartyMarketingEndpoint
{
    internal static RouteHandlerBuilder MapSetPartyMarketingEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPut("/{partyId:guid}/marketing",
                async (Guid partyId, SetPartyMarketingCommand body, IMediator mediator, CancellationToken ct) =>
                {
                    ArgumentNullException.ThrowIfNull(body);
                    return TypedResults.Ok(await mediator.Send(body with { PartyId = partyId }, ct));
                })
            .WithName("SetPartyMarketing")
            .WithSummary("Set source, legal basis and marketing status")
            .RequirePermission(PartiesPermissions.Parties.Contact);
    }
}
