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

/// <summary>Creates a service account (ADR-015 of tl-product-ideas): a machine identity in the tenant.</summary>
public static class CreateServiceAccountEndpoint
{
    public static RouteHandlerBuilder MapCreateServiceAccountEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/service-accounts", async (IMediator mediator, [FromBody] CreateServiceAccountCommand command, CancellationToken ct) =>
            {
                var created = await mediator.Send(command, ct);
                return TypedResults.Created($"/api/v1/identity/service-accounts/{created.Id}", created);
            })
            .WithName("CreateServiceAccount")
            .WithSummary("Create a service account")
            .WithDescription("A machine identity in the tenant with these roles. Giving roles also needs the permission to manage user roles. Change its roles later with POST /users/{id}/roles.")
            .RequirePermission(IdentityPermissions.ServiceAccounts.Manage)
            .Produces<ServiceAccountDto>(StatusCodes.Status201Created);
}
