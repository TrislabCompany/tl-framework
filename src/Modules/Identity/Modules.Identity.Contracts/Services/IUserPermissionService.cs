namespace Trislab.Modules.Identity.Contracts.Services;

/// <summary>
/// Service for user permission operations.
/// </summary>
public interface IUserPermissionService
{
    /// <summary>
    /// Gets all permissions for a user.
    /// </summary>
    Task<List<string>?> GetPermissionsAsync(string userId, CancellationToken cancellationToken);

    /// <summary>
    /// Checks if a user has a specific permission.
    /// </summary>
    Task<bool> HasPermissionAsync(string userId, string permission, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears everything cached about a user, in every tenant: their permissions and their info (name, image,
    /// language and roles, <c>GET /identity/me</c>). Then tells the user's open front ends with the realtime event
    /// <see cref="UserInfoChangedEvent"/>, so they fetch <c>/identity/me</c> and <c>/identity/permissions</c> again.
    /// Call it after every change to a user's roles, groups, memberships or profile.
    /// </summary>
    Task InvalidatePermissionCacheAsync(string userId, CancellationToken cancellationToken);

    /// <summary>The realtime event (SignalR, the user's <c>user:{id}</c> group) sent after a user's info or permissions changed.</summary>
    const string UserInfoChangedEvent = "UserInfoChanged";
}