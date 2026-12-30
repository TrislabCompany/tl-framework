using Trislab.Modules.Identity.Contracts.DTOs;
using Mediator;

namespace Trislab.Modules.Identity.Contracts.v1.Tenants.InviteToTenant;

/// <summary>
/// The product admin invites an address into a customer's tenant in the tenant's name (ADR-015 of tl-product-ideas),
/// for example while setting the tenant up with the customer. The invitation is the tenant's own, and the tenant's
/// audit trail records who sent it and why.
/// </summary>
public sealed record InviteToTenantCommand(
    string TenantId,
    string Email,
    string Reason,
    string? FirstName = null,
    string? LastName = null)
    : ICommand<InvitationDto>;
