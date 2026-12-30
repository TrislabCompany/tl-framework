using Trislab.Framework.Shared.Constants;
using System.Security.Claims;

namespace Trislab.Framework.Shared.Identity.Claims;

/// <summary>
/// Reads the claims an access token carries: the user id, the tenant and the expiry. The token has no e-mail, name
/// or role (ADR-015 of tl-product-ideas).
/// </summary>
public static class ClaimsPrincipalExtensions
{
    // Retrieves the tenant claim
    public static string? GetTenant(this ClaimsPrincipal principal) =>
        principal?.FindFirstValue(CustomClaims.Tenant);

    // Retrieves the user's ID
    public static string? GetUserId(this ClaimsPrincipal principal) =>
        principal?.FindFirstValue(ClaimTypes.NameIdentifier);

    // Retrieves the user's token expiration date
    public static DateTimeOffset GetExpiration(this ClaimsPrincipal principal)
    {
        var expiration = principal?.FindFirstValue(CustomClaims.Expiration);
        return expiration != null
            ? DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(expiration))
            : throw new InvalidOperationException("Expiration claim not found.");
    }

    // Helper method to extract claim value
    private static string? FindFirstValue(this ClaimsPrincipal principal, string claimType) =>
        principal?.FindFirst(claimType)?.Value;
}