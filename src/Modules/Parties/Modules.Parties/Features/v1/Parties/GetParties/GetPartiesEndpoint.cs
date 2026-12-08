using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.GetParties;

public static class GetPartiesEndpoint
{
    internal static RouteHandlerBuilder MapGetPartiesEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("/",
                (string? search, PartyKind? kind, Guid? organizationId, int? pageNumber, int? pageSize, IMediator mediator, CancellationToken ct) =>
                    mediator.Send(new GetPartiesQuery(search, kind, organizationId, pageNumber ?? 1, pageSize ?? 20), ct))
            .WithName("GetParties")
            .WithSummary("Search and list parties")
            .RequirePermission(PartiesPermissions.Parties.View);
    }
}
