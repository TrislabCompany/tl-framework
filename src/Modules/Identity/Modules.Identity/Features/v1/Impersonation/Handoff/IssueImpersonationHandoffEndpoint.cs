using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Trislab.Modules.Identity.Contracts.v1.Impersonation;
using Trislab.Modules.Identity.Contracts.v1.Impersonation.Handoff;
using Trislab.Modules.Identity.Features.v1.Tokens.TokenGeneration;

namespace Trislab.Modules.Identity.Features.v1.Impersonation.Handoff;

public static class IssueImpersonationHandoffEndpoint
{
    internal static RouteHandlerBuilder MapIssueImpersonationHandoffEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPost("/impersonation/handoff",
            [Authorize] async Task<Ok<ImpersonationHandoffResponse>>
            ([FromBody] IssueImpersonationHandoffCommand command,
             [FromServices] IMediator mediator,
             CancellationToken ct) => TypedResults.Ok(await mediator.Send(command, ct)))
            .RequireRateLimiting("auth")
            .WithName("IssueImpersonationHandoff")
            .WithSummary("Hand a running impersonation to another app")
            .WithDescription("Only an impersonation token can ask. Answers a one-time code, valid for a minute and for the named app only, that the other app's BFF redeems (POST /impersonation/handoff/redeem) for its own token of the same impersonation. The code is not a token; it is stored only as a hash.")
            .Produces<ImpersonationHandoffResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);
    }
}
