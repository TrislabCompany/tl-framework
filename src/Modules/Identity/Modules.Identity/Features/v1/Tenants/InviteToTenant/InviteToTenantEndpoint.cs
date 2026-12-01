using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.v1.Tenants.InviteToTenant;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Trislab.Modules.Identity.Features.v1.Tenants.InviteToTenant;

/// <summary>The product admin invites an address into a customer's tenant in its name; root only, audited there.</summary>
public static class InviteToTenantEndpoint
{
    public static RouteHandlerBuilder MapInviteToTenantEndpoint(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/tenants/{tenantId}/invitations", async (IMediator mediator, string tenantId, [FromBody] InviteToTenantRequest request, CancellationToken ct) =>
                TypedResults.Ok(await mediator.Send(
                    new InviteToTenantCommand(tenantId, request.Email, request.Reason, request.FirstName, request.LastName), ct)))
            .WithName("InviteToTenant")
            .WithSummary("Invite a user in a tenant's name")
            .WithDescription("The product admin only. The tenant's own invitation to a member without roles; its Admins give the roles. The tenant's audit trail records who sent it and why.")
            .RequirePermission(IdentityPermissions.Users.InviteToTenant)
            .RequireRateLimiting("auth")
            .Produces<InvitationDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);
}

/// <summary>The body of <c>POST /tenants/{tenantId}/invitations</c>.</summary>
public sealed record InviteToTenantRequest(string Email, string Reason, string? FirstName = null, string? LastName = null);
