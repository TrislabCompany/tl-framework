using FluentValidation;
using Finbuckle.MultiTenant.Abstractions;
using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Eventing.Abstractions;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.v1.Tenants.InviteToTenant;
using Trislab.Modules.Identity.Localization;
using Trislab.Modules.Identity.Services;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Trislab.Modules.Identity.Features.v1.Tenants.InviteToTenant;

public sealed class InviteToTenantCommandValidator : AbstractValidator<InviteToTenantCommand>
{
    public InviteToTenantCommandValidator()
    {
        RuleFor(c => c.TenantId).NotEmpty();
        RuleFor(c => c.Email).Cascade(CascadeMode.Stop).NotEmpty().EmailAddress().MaximumLength(256);

        // The tenant's Admins read the reason in their audit trail.
        RuleFor(c => c.Reason).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(500);
        RuleFor(c => c.FirstName).MaximumLength(100);
        RuleFor(c => c.LastName).MaximumLength(100);
    }
}

/// <summary>
/// The product admin's invitation in a tenant's name (ADR-015 of tl-product-ideas). Runs in the target tenant's own
/// scope, so the invitation is the tenant's and its rules apply (an active member or a pending invitation is refused).
/// </summary>
public sealed class InviteToTenantCommandHandler(
    ICurrentUser currentUser,
    IMultiTenantStore<AppTenantInfo, string> tenantStore,
    IEventTenantScope tenantScope,
    IServiceScopeFactory scopeFactory,
    IdentityAuditor auditor)
    : ICommandHandler<InviteToTenantCommand, InvitationDto>
{
    public async ValueTask<InvitationDto> Handle(InviteToTenantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!currentUser.IsAuthenticated())
        {
            throw new UnauthorizedException();
        }

        // Root only: the permission is root-only already; the check keeps it so if a role is ever misconfigured.
        if (!string.Equals(currentUser.GetTenant(), MultitenancyConstants.Root.Id, StringComparison.Ordinal))
        {
            throw new ForbiddenException("inviting in a tenant's name is for the product admin")
                .Localized<IdentityResources>("Identity.ProductAdminOnly");
        }

        // The root tenant's own users are invited the usual way; this is for customers' tenants.
        var tenant = string.Equals(command.TenantId, MultitenancyConstants.Root.Id, StringComparison.Ordinal)
            ? null
            : await tenantStore.GetAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            throw new NotFoundException("tenant not found")
                .Localized<IdentityResources>("Identity.TenantNotFound");
        }

        var productAdminId = currentUser.GetUserId().ToString();
        var email = command.Email.Trim();
        InvitationDto invitation = default!;
        var data = new Dictionary<string, object?>
        {
            ["productAdminId"] = productAdminId,
            ["productAdminTenant"] = MultitenancyConstants.Root.Id,
            ["tenant"] = tenant.Id,
            ["email"] = email,
            ["reason"] = command.Reason,
        };

        await tenantScope.ExecuteAsync(tenant.Id, async ct =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;

            invitation = await services.GetRequiredService<MembershipInvitationService>()
                .InviteAsync(email, command.FirstName, command.LastName, productAdminId, asAdmin: false, ct)
                .ConfigureAwait(false);

            // In the tenant's own audit trail, so its Admins see who invited in their name and why.
            await services.GetRequiredService<IdentityAuditor>().WriteAsync(
                SecurityAction.InvitedByProductAdmin, null, nameof(SecurityAction.InvitedByProductAdmin),
                data, AuditSeverity.Warning, ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        // And in root's, where the product admins' own actions are read.
        await auditor.WriteAsync(SecurityAction.InvitedByProductAdmin, null, nameof(SecurityAction.InvitedByProductAdmin),
            data, AuditSeverity.Warning, cancellationToken).ConfigureAwait(false);

        return invitation;
    }
}
