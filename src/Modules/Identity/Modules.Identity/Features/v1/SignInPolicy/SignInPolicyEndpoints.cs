using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.v1.SignInPolicy;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.SignInPolicy;

/// <summary>A tenant's sign-in policy (ADR-015 of tl-product-ideas): whether its members must sign in with a provider.</summary>
public static class SignInPolicyEndpoints
{
    public static RouteHandlerBuilder MapGetSignInPolicyEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/sign-in-policy", async (IMediator mediator, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(new GetSignInPolicyQuery(), ct)))
            .WithName("GetSignInPolicy")
            .WithSummary("Read the tenant's sign-in policy")
            .WithDescription("The provider the tenant's members must sign in with, if any, and the providers the product offers.")
            .RequirePermission(IdentityPermissions.SignInPolicy.View)
            .Produces<SignInPolicyDto>(StatusCodes.Status200OK);

    public static RouteHandlerBuilder MapSetSignInPolicyEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPut("/sign-in-policy", async (SetSignInPolicyCommand command, IMediator mediator, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(command, ct)))
            .WithName("SetSignInPolicy")
            .WithSummary("Require a single sign-on provider, or allow passwords again")
            .WithDescription(
                "Only a session signed in by the provider can require it (409 otherwise). Every other session of the tenant "
                + "ends at its next refresh, and a password no longer opens the tenant (403 Identity.SsoRequired).")
            .RequirePermission(IdentityPermissions.SignInPolicy.Manage)
            .Produces<SignInPolicyDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
