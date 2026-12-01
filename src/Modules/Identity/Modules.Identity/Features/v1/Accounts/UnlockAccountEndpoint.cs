using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.v1.Accounts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.Accounts;

/// <summary>The product admin unlocks a global account; root only, audited.</summary>
public static class UnlockAccountEndpoint
{
    public static RouteHandlerBuilder MapUnlockAccountEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/accounts/{id}/unlock", async (IMediator mediator, string id, [FromBody] AccountLockRequest request, CancellationToken ct) =>
            {
                await mediator.Send(new UnlockAccountCommand(id, request.Reason), ct);
                return TypedResults.NoContent();
            })
            .WithName("UnlockAccount")
            .WithSummary("Unlock an account")
            .WithDescription("The product admin only. The account can sign in again with its password; its old sessions stay ended. Audited in every tenant of the account, with the reason.")
            .RequirePermission(IdentityPermissions.Users.Lock)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
}
