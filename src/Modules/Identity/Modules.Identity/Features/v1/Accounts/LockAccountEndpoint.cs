using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.v1.Accounts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.Accounts;

/// <summary>The product admin locks a global account; root only, audited.</summary>
public static class LockAccountEndpoint
{
    public static RouteHandlerBuilder MapLockAccountEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/accounts/{id}/lock", async (IMediator mediator, string id, [FromBody] AccountLockRequest request, CancellationToken ct) =>
            {
                await mediator.Send(new LockAccountCommand(id, request.Reason), ct);
                return TypedResults.NoContent();
            })
            .WithName("LockAccount")
            .WithSummary("Lock an account")
            .WithDescription("The product admin only. Ends every session of the account in every tenant, takes the permissions from its access tokens and refuses its sign-ins and tokens until it is unlocked. A password reset doesn't unlock it. Audited in every tenant of the account, with the reason.")
            .RequirePermission(IdentityPermissions.Users.Lock)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
}

/// <summary>The body of <c>POST /accounts/{id}/lock</c> and <c>/unlock</c>: why, for the audit trail.</summary>
public sealed record AccountLockRequest(string Reason);
