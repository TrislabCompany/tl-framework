using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.v1.ServiceAccounts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.ServiceAccounts;

/// <summary>Service accounts and API keys (D-46 of tl-product-ideas), managed by a tenant's administrators.</summary>
public static class ServiceAccountEndpoint
{
    internal static void MapServiceAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/service-accounts");

        group.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(new GetServiceAccountsQuery(), ct)))
            .WithName("GetServiceAccounts")
            .WithSummary("List the tenant's service accounts and their keys")
            .WithDescription("Every service account of the tenant with its roles and keys. A key's secret is never shown again; its prefix names it.")
            .RequirePermission(IdentityPermissions.ServiceAccounts.View)
            .Produces<List<ServiceAccountDto>>(StatusCodes.Status200OK);

        group.MapPost("/", async (IMediator mediator, [FromBody] CreateServiceAccountCommand command, CancellationToken ct) =>
            {
                var created = await mediator.Send(command, ct);
                return TypedResults.Created($"/api/v1/identity/service-accounts/{created.Id}", created);
            })
            .WithName("CreateServiceAccount")
            .WithSummary("Create a service account")
            .WithDescription("A machine identity in the tenant with these roles. Giving roles also needs the permission to manage user roles. Change its roles later with POST /users/{id}/roles.")
            .RequirePermission(IdentityPermissions.ServiceAccounts.Manage)
            .Produces<ServiceAccountDto>(StatusCodes.Status201Created);

        group.MapDelete("/{id}", async (IMediator mediator, string id, CancellationToken ct) =>
            {
                await mediator.Send(new DeleteServiceAccountCommand(id), ct);
                return TypedResults.NoContent();
            })
            .WithName("DeleteServiceAccount")
            .WithSummary("Delete a service account")
            .WithDescription("Deactivates the service account and revokes all its keys at once.")
            .RequirePermission(IdentityPermissions.ServiceAccounts.Manage)
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost("/{id}/keys", async (IMediator mediator, string id, [FromBody] CreateApiKeyRequest request, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(new CreateApiKeyCommand(id, request.Name, request.ExpiresInDays), ct)))
            .WithName("CreateApiKey")
            .WithSummary("Create an API key")
            .WithDescription("Returns the key's secret once: only its hash is kept. Every key expires (1 to 365 days).")
            .RequirePermission(IdentityPermissions.ServiceAccounts.Manage)
            .Produces<CreatedApiKeyDto>(StatusCodes.Status200OK);

        group.MapDelete("/{id}/keys/{keyId:guid}", async (IMediator mediator, string id, Guid keyId, CancellationToken ct) =>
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

    /// <summary>
    /// <c>POST /identity/token/key</c>: a service account's sign-in. Anonymous by nature (the key is the credential),
    /// rate limited like every sign-in, and the same 401 for every refusal.
    /// </summary>
    internal static RouteHandlerBuilder MapExchangeApiKeyEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/token/key", async (IMediator mediator, [FromBody] ExchangeApiKeyCommand command, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(command, ct)))
            .AllowAnonymous()
            .WithName("ExchangeApiKey")
            .WithSummary("Exchange an API key for an access token")
            .WithDescription("A service account's sign-in: the key buys a 15-minute access token in its tenant, with the account's roles. There is no refresh token; exchange the key again.")
            .Produces<ApiKeyTokenResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);
}

/// <summary>The body of <c>POST /service-accounts/{id}/keys</c>.</summary>
public sealed record CreateApiKeyRequest(string Name, int ExpiresInDays);
