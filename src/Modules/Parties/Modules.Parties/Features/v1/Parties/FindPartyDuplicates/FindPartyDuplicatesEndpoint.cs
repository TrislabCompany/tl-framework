using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.FindPartyDuplicates;

public static class FindPartyDuplicatesEndpoint
{
    internal static RouteHandlerBuilder MapFindPartyDuplicatesEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("/duplicates",
                (string? email, string? taxNumber, Guid? excludePartyId, IMediator mediator, CancellationToken ct) =>
                    mediator.Send(new FindPartyDuplicatesQuery(email, taxNumber, excludePartyId), ct))
            .WithName("FindPartyDuplicates")
            .WithSummary("Parties that already have this e-mail or tax number")
            .RequirePermission(PartiesPermissions.Parties.View);
    }
}
