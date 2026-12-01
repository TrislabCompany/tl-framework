using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.v1.ServiceAccounts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.ServiceAccounts;

/// <summary>Revokes one API key of a service account.</summary>
public static class RevokeApiKeyEndpoint
{
    public static RouteHandlerBuilder MapRevokeApiKeyEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapDelete("/service-accounts/{id}/keys/{keyId:guid}", async (IMediator mediator, string id, Guid keyId, CancellationToken ct) =>
            {
                await mediator.Send(new RevokeApiKeyCommand(id, keyId), ct);
                return TypedResults.NoContent();
            })
            .WithName("RevokeApiKey")
            .WithSummary("Revoke an API key")
            .WithDescription("The key is refused from now on. An access token it already bought lives until it expires (15 minutes at most).")
            .RequirePermission(IdentityPermissions.ServiceAccounts.Manage)
            .Produces(StatusCodes.Status204NoContent);
}
