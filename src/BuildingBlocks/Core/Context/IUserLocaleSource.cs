using System.Security.Claims;

namespace Trislab.Framework.Core.Context;

/// <summary>
/// The language the signed-in user chose, read from the user store (cached), never from the access token: the
/// token carries only ids (ADR-015 of tl-product-ideas). The Identity module implements it; a host without it falls
/// through to the browser's language.
/// </summary>
public interface IUserLocaleSource
{
    /// <summary>The user's chosen locale, or null when they chose none, are impersonated or aren't a member.</summary>
    ValueTask<string?> GetLocaleAsync(ClaimsPrincipal user, CancellationToken cancellationToken);
}
