using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.v1.Tokens.Sso;
using Trislab.Modules.Identity.Features.v1.Tokens.TokenGeneration;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.Tokens.Sso;

/// <summary>
/// <c>POST /identity/token/sso</c>: a sign-in with single sign-on. The front end's BFF runs the OpenID Connect code
/// flow with PKCE and sends the provider's ID token here; anonymous by nature (the token is the credential) and
/// rate limited like every sign-in.
/// </summary>
public static class ExchangeSsoTokenEndpoint
{
    public static RouteHandlerBuilder MapExchangeSsoTokenEndpoint(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        return endpoints.MapPost("/token/sso",
            [AllowAnonymous] async Task<Ok<SignInResponse>>
            ([FromBody] ExchangeSsoTokenCommand command,
            [FromHeader] string? tenant,
            [FromHeader(Name = GenerateTokenEndpoint.AppHeader)] string? app,
            [FromServices] IMediator mediator,
            CancellationToken ct) =>
            {
                // The headers are the only source of these two: the body cannot set them.
                var response = await mediator.Send(command with { Tenant = tenant, App = app }, ct);
                return TypedResults.Ok(response);
            })
            .WithName("ExchangeSsoToken")
            .WithSummary("Sign in with single sign-on")
            .WithDescription("Send the provider's name and its ID token, from the OpenID Connect code flow the front end's BFF ran. The token must be signed by the provider, meant for our client id, at most a few minutes old and unused. The account is the one linked to the provider's subject, or at the first sign-in the one with the token's verified e-mail address. SSO never creates an account. The answer, the tenant and the 'X-Trislab-App' header work as for POST /token/issue.")
            .Produces<SignInResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}
