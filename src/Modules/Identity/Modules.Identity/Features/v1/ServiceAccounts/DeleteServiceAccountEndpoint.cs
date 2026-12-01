using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.v1.ServiceAccounts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.ServiceAccounts;

/// <summary>Deletes a service account: deactivates it and revokes all its keys.</summary>
public static class DeleteServiceAccountEndpoint
{
    public static RouteHandlerBuilder MapDeleteServiceAccountEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("/service-accounts/{id}", async (IMediator mediator, string id, CancellationToken ct) =>
            {
                await mediator.Send(new DeleteServiceAccountCommand(id), ct);
                return TypedResults.NoContent();
            })
            .WithName("DeleteServiceAccount")
            .WithSummary("Delete a service account")
            .WithDescription("Deactivates the service account and revokes all its keys at once.")
            .RequirePermission(IdentityPermissions.ServiceAccounts.Manage)
            .Produces(StatusCodes.Status204NoContent);
}
