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

public static class ExchangeImpersonationHandoffEndpoint
{
    internal static RouteHandlerBuilder MapRedeemImpersonationHandoffEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPost("/impersonation/handoff/redeem",
            [AllowAnonymous] async Task<Ok<ImpersonationResponse>>
            ([FromBody] RedeemImpersonationHandoffCommand command,
             [FromHeader(Name = GenerateTokenEndpoint.AppHeader)] string? app,
             [FromServices] IMediator mediator,
             CancellationToken ct) => TypedResults.Ok(await mediator.Send(command with { App = app }, ct)))
            .RequireRateLimiting("auth")
            .WithName("RedeemImpersonationHandoff")
            .WithSummary("Redeem an impersonation handoff code")
            .WithDescription("Called by an app's BFF, never by a browser. The code works once, within a minute, for the app named in X-Trislab-App only. Answers an access token (read-only, no refresh token) of the same impersonation, which ends when the impersonation ends. Any refusal is the same 401.")
            .Produces<ImpersonationResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);
    }
}
