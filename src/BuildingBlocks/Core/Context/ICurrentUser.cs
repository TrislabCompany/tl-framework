using System.Security.Claims;

namespace Trislab.Framework.Core.Context;

/// <summary>
/// The signed-in user of the current request: their id, tenant and claims. The access token carries only ids
/// (ADR-015 of tl-product-ideas): a name, an e-mail or the roles come from the Identity module (<c>IIdentityService</c>,
/// <c>GET /identity/me</c>), never from here.
/// </summary>
public interface ICurrentUser
{
    /// <summary>
    /// Gets the unique identifier of the current user.
    /// </summary>
    /// <returns>The user's unique identifier.</returns>
    Guid GetUserId();

    /// <summary>
    /// Gets the tenant identifier that the current user belongs to.
    /// </summary>
    /// <returns>The tenant identifier, or null if not in a multi-tenant context.</returns>
    string? GetTenant();

    /// <summary>
    /// Determines whether the current user is authenticated.
    /// </summary>
    /// <returns>true if the user is authenticated; otherwise, false.</returns>
    bool IsAuthenticated();

    /// <summary>
    /// Gets all claims associated with the current user.
    /// </summary>
    /// <returns>A collection of user claims, or null if no claims are available.</returns>
    IEnumerable<Claim>? GetUserClaims();
}