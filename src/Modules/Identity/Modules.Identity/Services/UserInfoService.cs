using System.Collections.Immutable;
using System.Security.Claims;
using Trislab.Framework.Core.Context;
using Trislab.Framework.Eventing.Abstractions;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Identity.Claims;
using Trislab.Modules.Identity.Caching;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Trislab.Modules.Identity.Services;

/// <summary>
/// The signed-in user's name, e-mail, image, language and roles in one tenant, which the access token no longer
/// carries (ADR-015 of tl-product-ideas). Cached per user and tenant under the user's tag, the same tag as their
/// permissions, so every role, group or membership change that clears the permissions clears this too.
/// </summary>
internal sealed class UserInfoService(HybridCache cache, IEventTenantScope tenantScope, IServiceScopeFactory scopeFactory)
    : IUserLocaleSource
{
    private static readonly HybridCacheEntryOptions EntryOptions = new()
    {
        Expiration = TimeSpan.FromHours(1),
        LocalCacheExpiration = TimeSpan.FromMinutes(2),
        Flags = HybridCacheEntryFlags.DisableCompression,
    };

    /// <summary>The member in that tenant, or null when they aren't an active member there.</summary>
    public ValueTask<UserInfo?> GetAsync(string userId, string tenantId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentException.ThrowIfNullOrEmpty(tenantId);

        return cache.GetOrCreateAsync(
            EntryKey(userId, tenantId),
            (Service: this, UserId: userId, TenantId: tenantId),
            static (state, ct) => state.Service.LoadAsync(state.UserId, state.TenantId, ct),
            options: EntryOptions,
            tags: [UserPermissionService.UserTag(userId)],
            cancellationToken: cancellationToken);
    }

    /// <summary>Drops every cached entry of the user (their info and their permissions, in all tenants).</summary>
    public Task InvalidateAsync(string userId, CancellationToken cancellationToken) =>
        cache.RemoveByTagAsync(UserPermissionService.UserTag(userId), cancellationToken).AsTask();

    public async ValueTask<string?> GetLocaleAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        // While impersonating, the product admin reads in their own language (the browser's), not the user's.
        if (user.Identity?.IsAuthenticated != true
            || !string.IsNullOrEmpty(user.FindFirst(ClaimConstants.ActorSubject)?.Value)
            || user.GetUserId() is not { Length: > 0 } userId
            || user.GetTenant() is not { Length: > 0 } tenantId)
        {
            return null;
        }

        var info = await GetAsync(userId, tenantId, cancellationToken).ConfigureAwait(false);
        return info?.Locale;
    }

    internal static string EntryKey(string userId, string tenantId) => $"{UserPermissionService.UserTag(userId)}:me:t:{tenantId}";

    private async ValueTask<UserInfo?> LoadAsync(string userId, string tenantId, CancellationToken cancellationToken)
    {
        // Roles, groups and the membership are tenant-scoped: read them in the tenant's own scope, whatever tenant
        // the current request resolved to.
        UserInfo? result = null;
        await tenantScope.ExecuteAsync(tenantId, async token =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            result = await LoadInScopeAsync(scope.ServiceProvider, userId, token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        return result;
    }

    private static async Task<UserInfo?> LoadInScopeAsync(IServiceProvider services, string userId, CancellationToken ct)
    {
        var member = await IdentityService.FindMemberInScopeAsync(services.GetRequiredService<IdentityDbContext>(), userId, ct)
            .ConfigureAwait(false);
        if (member is not { IsActive: true, User: { } user })
        {
            return null;
        }

        var directRoles = await services.GetRequiredService<UserManager<TrislabUser>>().GetRolesAsync(user).ConfigureAwait(false);
        var viaGroups = await services.GetRequiredService<IGroupRoleService>().GetUserGroupRolesAsync(user.Id, ct).ConfigureAwait(false);

        return new UserInfo(
            user.Id,
            user.Email ?? string.Empty,
            user.FirstName,
            user.LastName,
            user.ImageUrl?.ToString(),
            string.IsNullOrWhiteSpace(user.Locale) ? null : user.Locale,
            [.. directRoles.Union(viaGroups).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }
}
