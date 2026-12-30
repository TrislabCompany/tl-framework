using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.v1.ServiceAccounts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.ServiceAccounts;

/// <summary>Lists the tenant's service accounts (ADR-015 of tl-product-ideas) with their roles and keys.</summary>
public static class GetServiceAccountsEndpoint
{
    public static RouteHandlerBuilder MapGetServiceAccountsEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/service-accounts", async (IMediator mediator, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(new GetServiceAccountsQuery(), ct)))
            .WithName("GetServiceAccounts")
            .WithSummary("List the tenant's service accounts and their keys")
            .WithDescription("Every service account of the tenant with its roles and keys. A key's secret is never shown again; its prefix names it.")
            .RequirePermission(IdentityPermissions.ServiceAccounts.View)
            .Produces<List<ServiceAccountDto>>(StatusCodes.Status200OK);
}
