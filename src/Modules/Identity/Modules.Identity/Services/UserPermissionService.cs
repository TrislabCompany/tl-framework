using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using Trislab.Framework.Caching;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Identity.Claims;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Identity.Caching;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Trislab.Framework.Web.Realtime;

namespace Trislab.Modules.Identity.Services;

internal sealed class UserPermissionService(
    UserManager<TrislabUser> userManager,
    RoleManager<TrislabRole> roleManager,
    IdentityDbContext db,
    HybridCache cache,
    ITenantAccessor tenantAccessor,
    IHttpContextAccessor httpContextAccessor,
    IServiceScopeFactory scopeFactory,
    IServiceProvider services,
    ILogger<UserPermissionService> logger) : IUserPermissionService
{
    // Hoisted to avoid per-call allocations. Small payload (< 4 KB after base64), so compression
    // CPU beats the marginal network savings — disable it for this hot path.
    private static readonly HybridCacheEntryOptions EntryOptions = new()
    {
        Expiration = TimeSpan.FromHours(1),
        LocalCacheExpiration = TimeSpan.FromMinutes(2),
        Flags = HybridCacheEntryFlags.DisableCompression,
    };

    public async Task<List<string>?> GetPermissionsAsync(string userId, CancellationToken cancellationToken)
    {
        var set = await GetOrLoadAsync(userId, cancellationToken).ConfigureAwait(false);

        // Copy to a new List<string> to preserve the public contract; ~50 ns is negligible vs the
        // JSON deserialization we'd otherwise pay per L1 hit without the [ImmutableObject] optimization.
        return [.. set.Values];
    }

    public async Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken cancellationToken = default)
    {
        // Fast path: use the cached PermissionSet directly to avoid materializing a List<string>
        // just to check a single permission. Shares the cache entry with GetPermissionsAsync.
        var set = await GetOrLoadAsync(userId, cancellationToken).ConfigureAwait(false);
        return set.Contains(permission);
    }

    // A user is global and has roles in each tenant, so an entry is per user and tenant. Every entry of a
    // user carries the user's tag, so one invalidation clears the user's permissions in all tenants.
    // The user's info (UserInfoService) carries the same tag, so it is cleared too.
    public async Task InvalidatePermissionCacheAsync(string userId, CancellationToken cancellationToken)
    {
        await cache.RemoveByTagAsync(UserTag(userId), cancellationToken).ConfigureAwait(false);

        // A host without SignalR (the migrator, a job host) has no hub: the caches are cleared, nobody to tell.
        if (services.GetService<IHubContext<AppHub>>() is not { } hub)
        {
            return;
        }

        try
        {
            await hub.Clients.Group($"user:{userId}")
                .SendAsync(IUserPermissionService.UserInfoChangedEvent, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The change is saved and the caches are cleared; an open page that misses the event catches up on
            // its next fetch. A backplane outage must not fail a role change.
            logger.LogWarning(ex, "Could not send {Event} to user {UserId}", IUserPermissionService.UserInfoChangedEvent, userId);
        }
    }

    internal static string UserTag(string userId) => CacheKeys.UserPermissions(userId);

    internal static string EntryKey(string userId, string? tenantId) => $"{CacheKeys.UserPermissions(userId)}:t:{tenantId}";

    private ValueTask<PermissionSet> GetOrLoadAsync(string userId, CancellationToken cancellationToken)
    {
        // Stateless factory overload — the factory is a static method group, so the runtime
        // reuses a cached delegate and no closure is allocated per call (including L1 hits).
        var homeTenant = CallerTenantOtherThanResolved(userId);
        var state = new FactoryState(userManager, roleManager, db, homeTenant, scopeFactory, userId);
        var tenantId = homeTenant ?? tenantAccessor.TenantInfo?.Id;

        return cache.GetOrCreateAsync(
            EntryKey(userId, tenantId),
            state,
            LoadPermissionsAsync,
            options: EntryOptions,
            tags: [CacheKeys.Tags.Permissions, UserTag(userId)],
            cancellationToken: cancellationToken);
    }

    // The cache key carries no tenant, and a root operator's request can resolve to another tenant through
    // the tenant-header override. Loading under the request's tenant would not find the user there, so a cold
    // entry turned a valid cross-tenant request into a 401. When the checked user is the caller and the caller's
    // tenant claim differs from the resolved tenant, the set is loaded under the claim's tenant instead.
    private string? CallerTenantOtherThanResolved(string userId)
    {
        var caller = httpContextAccessor.HttpContext?.User;
        if (caller?.Identity?.IsAuthenticated != true
            || !string.Equals(caller.GetUserId(), userId, StringComparison.Ordinal)
            || caller.GetTenant() is not { Length: > 0 } claimTenant)
        {
            return null;
        }

        return string.Equals(claimTenant, tenantAccessor.TenantInfo?.Id, StringComparison.Ordinal)
            ? null
            : claimTenant;
    }

    private static async ValueTask<PermissionSet> LoadPermissionsAsync(FactoryState s, CancellationToken ct)
    {
        if (s.HomeTenantId is not { } homeTenantId)
        {
            return await LoadInCurrentTenantAsync(s.UserManager, s.RoleManager, s.Db, s.UserId, ct).ConfigureAwait(false);
        }

        await using var scope = s.ScopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var homeTenant = await services.GetRequiredService<IMultiTenantStore<AppTenantInfo, string>>()
            .GetAsync(homeTenantId, ct).ConfigureAwait(false)
            ?? throw new UnauthorizedException();
        using var tenantUse = services.GetRequiredService<ITenantAccessor>().Use(homeTenant);

        return await LoadInCurrentTenantAsync(
            services.GetRequiredService<UserManager<TrislabUser>>(),
            services.GetRequiredService<RoleManager<TrislabRole>>(),
            services.GetRequiredService<IdentityDbContext>(),
            s.UserId,
            ct).ConfigureAwait(false);
    }

    private static async Task<PermissionSet> LoadInCurrentTenantAsync(
        UserManager<TrislabUser> userManager,
        RoleManager<TrislabRole> roleManager,
        IdentityDbContext db,
        string userId,
        CancellationToken ct)
    {
        // The membership filter limits users to the tenant's members; a deactivated member has no permissions.
        var user = await userManager.FindByIdAsync(userId).ConfigureAwait(false);
        _ = user ?? throw new UnauthorizedException();
        if (user.LockedOnUtc is not null)
        {
            return PermissionSet.Empty;
        }

        if (!await db.TenantMemberships.AnyAsync(m => m.UserId == userId && m.IsActive, ct).ConfigureAwait(false))
        {
            return PermissionSet.Empty;
        }

        var userRoles = await userManager.GetRolesAsync(user).ConfigureAwait(false);

        var directRoleIds = await roleManager.Roles
            .Where(r => userRoles.Contains(r.Name!))
            .Select(r => r.Id)
            .ToListAsync(ct).ConfigureAwait(false);

        // Group-derived roles confer permissions too — the JWT already unions them
        // (IdentityService.AddRoleClaimsAsync) and every group mutation invalidates this
        // cache entry, so the effective set must include roles reachable via UserGroups.
        var groupRoleIds = await db.GroupRoles
            .Where(gr => db.UserGroups
                .Where(ug => ug.UserId == userId)
                .Select(ug => ug.GroupId)
                .Contains(gr.GroupId))
            .Select(gr => gr.RoleId)
            .Distinct()
            .ToListAsync(ct).ConfigureAwait(false);

        var roleIds = directRoleIds.Union(groupRoleIds, StringComparer.Ordinal).ToList();

        if (roleIds.Count == 0)
        {
            return PermissionSet.Empty;
        }

        // Single query across all role IDs — cheaper than the old N+1 loop.
        var perms = await db.RoleClaims
            .Where(rc => roleIds.Contains(rc.RoleId) && rc.ClaimType == ClaimConstants.Permission)
            .Select(rc => rc.ClaimValue!)
            .Distinct()
            .ToListAsync(ct).ConfigureAwait(false);

        return perms.Count == 0
            ? PermissionSet.Empty
            : new PermissionSet([.. perms]);
    }

    // Struct state flows through HybridCache's TState parameter — avoids closure allocation.
    private readonly record struct FactoryState(
        UserManager<TrislabUser> UserManager,
        RoleManager<TrislabRole> RoleManager,
        IdentityDbContext Db,
        string? HomeTenantId,
        IServiceScopeFactory ScopeFactory,
        string UserId);
}
