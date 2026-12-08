using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Framework.Web.Idempotency;
using Trislab.Modules.Parties.Contracts.Authorization;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.CreateParty;

public static class CreatePartyEndpoint
{
    internal static RouteHandlerBuilder MapCreatePartyEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPost("/",
                async (CreatePartyCommand command, IMediator mediator, CancellationToken ct) =>
                    TypedResults.Ok(await mediator.Send(command, ct)))
            .WithName("CreateParty")
            .WithSummary("Create a party (409 with the existing ids when the e-mail or tax number exists, unless allowDuplicate)")
            .RequirePermission(PartiesPermissions.Parties.Create)
            .WithIdempotency();
    }
}
