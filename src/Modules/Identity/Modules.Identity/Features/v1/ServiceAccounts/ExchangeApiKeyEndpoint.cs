using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.v1.ServiceAccounts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.ServiceAccounts;

/// <summary>
/// <c>POST /identity/token/key</c>: a service account's sign-in. Anonymous by nature (the key is the credential),
/// rate limited like every sign-in, and the same 401 for every refusal.
/// </summary>
public static class ExchangeApiKeyEndpoint
{
    public static RouteHandlerBuilder MapExchangeApiKeyEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/token/key", async (IMediator mediator, [FromBody] ExchangeApiKeyCommand command, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(command, ct)))
            .AllowAnonymous()
            .WithName("ExchangeApiKey")
            .WithSummary("Exchange an API key for an access token")
            .WithDescription("A service account's sign-in: the key buys a 15-minute access token in its tenant, with the account's roles. There is no refresh token; exchange the key again.")
            .Produces<ApiKeyTokenResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);
}
