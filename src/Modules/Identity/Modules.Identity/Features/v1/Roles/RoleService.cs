using System.Net;
using Finbuckle.MultiTenant.Abstractions;
using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Persistence;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Localization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Services;

namespace Trislab.Modules.Identity.Features.v1.Roles;

public sealed class RoleService(RoleManager<TrislabRole> roleManager,
    IdentityDbContext context,
    ITenantAccessor multiTenantContextAccessor,
    ICurrentUser currentUser,
    IUserPermissionService userPermissionService,
    IdentityAuditor auditor) : IRoleService
{
    // Every change to a role is a security event (ADR-015): audited in the tenant, with the role as the subject.
    private ValueTask AuditAsync(SecurityAction action, TrislabRole role, Dictionary<string, object?> data, CancellationToken cancellationToken)
    {
        data["roleName"] = role.Name;
        data["actorId"] = currentUser.GetUserId().ToString();
        return auditor.WriteAsync(action, role.Id, action.ToString(), data, ct: cancellationToken);
    }

    // Invalidate every user whose effective permissions may have shifted from a role mutation:
    // direct holders (AspNetUserRoles) and group-derived holders (members of groups carrying this role).
    private async Task InvalidateAffectedUsersAsync(string roleId, CancellationToken cancellationToken)
    {
        var role = await roleManager.FindByIdAsync(roleId);
        if (role?.Name is null)
        {
            return;
        }

        // Direct role holders via AspNetUserRoles join.
        var directUserIds = await context.UserRoles
            .Where(ur => ur.RoleId == roleId)
            .Select(ur => ur.UserId)
            .ToListAsync(cancellationToken);

        // Group-derived role holders.
        var groupUserIds = await context.GroupRoles
            .Where(gr => gr.RoleId == roleId)
            .SelectMany(gr => context.UserGroups
                .Where(ug => ug.GroupId == gr.GroupId)
                .Select(ug => ug.UserId))
            .ToListAsync(cancellationToken);

        foreach (var userId in directUserIds.Concat(groupUserIds).Distinct())
        {
            await userPermissionService.InvalidatePermissionCacheAsync(userId, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<PagedResponse<RoleDto>> GetRolesAsync(
        int pageNumber = 1,
        int pageSize = 20,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        if (roleManager is null)
            throw new NotFoundException("RoleManager<TrislabRole> not resolved. Check Identity registration.")
                .Localized<IdentityResources>("Identity.RoleManagerNotResolved");

        if (roleManager.Roles is null)
            throw new NotFoundException("Role store not configured. Ensure .AddRoles<TrislabRole>() and EF stores.")
                .Localized<IdentityResources>("Identity.RoleStoreNotConfigured");

        var page = Math.Max(1, pageNumber);
        var size = Math.Clamp(pageSize, 1, 200);

        var query = roleManager.Roles.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var needle = search.Trim().ToLowerInvariant();
            query = query.Where(r =>
                (r.Name != null && r.Name.ToLower().Contains(needle))
                || (r.Description != null && r.Description.ToLower().Contains(needle)));
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await query
            .OrderBy(r => r.Name)
            .ThenBy(r => r.Id)
            .Skip(PaginationExtensions.GetOffset(page, size))
            .Take(size)
            .Select(r => new RoleDto { Id = r.Id, Name = r.Name!, Description = r.Description })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new PagedResponse<RoleDto>
        {
            Items = rows,
            PageNumber = page,
            PageSize = size,
            TotalCount = total,
            TotalPages = (int)Math.Ceiling(total / (double)size),
        };
    }

    public async Task<RoleDto?> GetRoleAsync(string id, CancellationToken cancellationToken = default)
    {
        TrislabRole? role = await roleManager.FindByIdAsync(id);

        _ = role ?? throw new NotFoundException("role not found").Localized<IdentityResources>("Identity.RoleNotFound");

        return new RoleDto { Id = role.Id, Name = role.Name!, Description = role.Description };
    }

    public async Task<RoleDto> CreateOrUpdateRoleAsync(string roleId, string name, string description, CancellationToken cancellationToken = default)
    {
        TrislabRole? role = string.IsNullOrEmpty(roleId)
            ? null
            : await roleManager.FindByIdAsync(roleId);

        if (role != null)
        {
            // System roles cannot be modified — neither renamed nor re-described.
            EnsureNotSystemRole(role.Name, "System roles cannot be modified.", "Identity.SystemRoleCannotBeModified");
            // And no custom role can be renamed to a system role's name.
            EnsureNotSystemRole(name, "Cannot rename a role to a system role's name.", "Identity.CannotRenameToSystemRole");

            var previousName = role.Name;
            var previousDescription = role.Description;
            if (previousName != name || previousDescription != description)
            {
                role.Name = name;
                role.Description = description;
                EnsureSucceeded(await roleManager.UpdateAsync(role));
                await AuditAsync(SecurityAction.RoleUpdated, role, new() { ["previousName"] = previousName }, cancellationToken).ConfigureAwait(false);
            }
        }
        else
        {
            // No new role can be created using a system role's name.
            EnsureNotSystemRole(name, "Cannot create a role using a system role's name.", "Identity.CannotCreateWithSystemRoleName");

            role = new TrislabRole(name, description);
            EnsureSucceeded(await roleManager.CreateAsync(role));
            await AuditAsync(SecurityAction.RoleCreated, role, [], cancellationToken).ConfigureAwait(false);
        }

        return new RoleDto { Id = role.Id, Name = role.Name!, Description = role.Description };
    }

    public async Task DeleteRoleAsync(string id, CancellationToken cancellationToken = default)
    {
        TrislabRole? role = await roleManager.FindByIdAsync(id);

        _ = role ?? throw new NotFoundException("role not found").Localized<IdentityResources>("Identity.RoleNotFound");

        EnsureNotSystemRole(role.Name, "System roles cannot be deleted.", "Identity.SystemRolesCannotBeDeleted");

        // Snapshot affected users BEFORE the cascade removes the role-mapping rows,
        // otherwise the lookup returns an empty set after delete.
        await InvalidateAffectedUsersAsync(id, cancellationToken).ConfigureAwait(false);

        EnsureSucceeded(await roleManager.DeleteAsync(role));
        await AuditAsync(SecurityAction.RoleDeleted, role, [], cancellationToken).ConfigureAwait(false);
    }

    public async Task<RoleDto> GetWithPermissionsAsync(string id, CancellationToken cancellationToken = default)
    {
        var role = await GetRoleAsync(id, cancellationToken);
        _ = role ?? throw new NotFoundException("role not found").Localized<IdentityResources>("Identity.RoleNotFound");

        role.Permissions = await context.RoleClaims
            .AsNoTracking()
            .Where(c => c.RoleId == id && c.ClaimType == ClaimConstants.Permission)
            .Select(c => c.ClaimValue!)
            .ToListAsync(cancellationToken);

        return role;
    }

    public async Task<string> UpdatePermissionsAsync(string roleId, List<string> permissions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissions);

        var role = await roleManager.FindByIdAsync(roleId)
            ?? throw new NotFoundException("role not found").Localized<IdentityResources>("Identity.RoleNotFound");

        EnsureNotSystemRole(role.Name, "System role permissions are managed by the framework and cannot be modified.", "Identity.SystemRolePermissionsManaged");
        FilterRootPermissions(permissions);

        var currentClaims = await roleManager.GetClaimsAsync(role);
        var held = currentClaims.Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        var granted = permissions.Where(p => !string.IsNullOrEmpty(p) && !held.Contains(p)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var revoked = held.Where(p => !permissions.Contains(p)).Order(StringComparer.Ordinal).ToList();
        await RemoveRevokedPermissionsAsync(role, currentClaims, permissions, cancellationToken);
        await AddNewPermissionsAsync(role, currentClaims, permissions, cancellationToken);
        if (granted.Count > 0 || revoked.Count > 0)
        {
            await AuditAsync(SecurityAction.RolePermissionsChanged, role, new() { ["granted"] = granted, ["revoked"] = revoked }, cancellationToken).ConfigureAwait(false);
        }

        // Permissions on the role just changed — every user reachable through this
        // role (directly or via group membership) now has a stale cache entry.
        await InvalidateAffectedUsersAsync(roleId, cancellationToken).ConfigureAwait(false);

        return "permissions updated";
    }

    // A failed save is an error, never an audited change: a duplicate name, a validation error or a concurrency
    // conflict stops here, before the audit.
    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            var errors = result.Errors.Select(error => error.Description).ToList();
            throw new CustomException("operation failed", errors)
                .Localized<IdentityResources>("Identity.OperationFailed");
        }
    }

    private static void EnsureNotSystemRole(string? roleName, string message, string messageKey)
    {
        if (!string.IsNullOrEmpty(roleName) && RoleConstants.IsDefault(roleName))
        {
            throw new CustomException(message, Array.Empty<string>(), HttpStatusCode.BadRequest)
                .Localized<IdentityResources>(messageKey);
        }
    }

    private void FilterRootPermissions(List<string> permissions)
    {
        if (multiTenantContextAccessor?.TenantInfo?.Id == MultitenancyConstants.Root.Id)
        {
            // The root operator may manage root-only permissions.
            return;
        }

        // Strip every permission flagged IsRoot in the registry. (A prior prefix check on "Permissions.Root."
        // was a no-op — no root perm uses that prefix — letting a tenant admin grant themselves root perms.)
        var rootOnly = PermissionConstants.Root.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        permissions.RemoveAll(rootOnly.Contains);
    }

    private async Task RemoveRevokedPermissionsAsync(TrislabRole role, IList<System.Security.Claims.Claim> currentClaims, List<string> permissions, CancellationToken cancellationToken = default)
    {
        var claimsToRemove = currentClaims.Where(c => !permissions.Exists(p => p == c.Value));

        foreach (var claim in claimsToRemove)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await roleManager.RemoveClaimAsync(role, claim);
            if (!result.Succeeded)
            {
                var errors = result.Errors.Select(error => error.Description).ToList();
                throw new CustomException("operation failed", errors)
                    .Localized<IdentityResources>("Identity.OperationFailed");
            }
        }
    }

    private async Task AddNewPermissionsAsync(TrislabRole role, IList<System.Security.Claims.Claim> currentClaims, List<string> permissions, CancellationToken cancellationToken = default)
    {
        var newPermissions = permissions
            .Where(p => !string.IsNullOrEmpty(p) && !currentClaims.Any(c => c.Value == p))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (string permission in newPermissions)
        {
            context.RoleClaims.Add(new TrislabRoleClaim
            {
                RoleId = role.Id,
                ClaimType = ClaimConstants.Permission,
                ClaimValue = permission,
                CreatedBy = currentUser.GetUserId().ToString()
            });
        }

        if (newPermissions.Count > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }
    }
}