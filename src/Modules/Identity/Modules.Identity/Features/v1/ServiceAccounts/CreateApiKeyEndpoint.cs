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

/// <summary>Creates an API key for a service account; its secret is shown once.</summary>
public static class CreateApiKeyEndpoint
{
    public static RouteHandlerBuilder MapCreateApiKeyEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/service-accounts/{id}/keys", async (IMediator mediator, string id, [FromBody] CreateApiKeyRequest request, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(new CreateApiKeyCommand(id, request.Name, request.ExpiresInDays), ct)))
            .WithName("CreateApiKey")
            .WithSummary("Create an API key")
            .WithDescription("Returns the key's secret once: only its hash is kept. Every key expires (1 to 365 days).")
            .RequirePermission(IdentityPermissions.ServiceAccounts.Manage)
            .Produces<CreatedApiKeyDto>(StatusCodes.Status200OK);
}

/// <summary>The body of <c>POST /service-accounts/{id}/keys</c>.</summary>
public sealed record CreateApiKeyRequest(string Name, int ExpiresInDays);
