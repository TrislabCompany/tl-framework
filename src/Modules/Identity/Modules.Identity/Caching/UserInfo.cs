using System.Collections.Immutable;
using System.ComponentModel;

namespace Trislab.Modules.Identity.Caching;

/// <summary>
/// A member as the front ends and the server read them, in one tenant: the cache value of
/// <see cref="Services.UserInfoService"/>. The image is the stored value; the endpoint makes it absolute.
/// </summary>
/// <remarks>
/// Must stay <c>sealed</c> + <see cref="ImmutableObjectAttribute"/>, like <see cref="PermissionSet"/>, so HybridCache
/// reuses the in-process instance on an L1 hit.
/// </remarks>
[ImmutableObject(true)]
internal sealed record UserInfo(
    string Id,
    string Email,
    string? FirstName,
    string? LastName,
    string? ImageUrl,
    string? Locale,
    ImmutableArray<string> Roles)
{
    /// <summary>The full name, or the e-mail when the account has no name.</summary>
    public static string DisplayNameOf(string? firstName, string? lastName, string? email)
    {
        var fullName = $"{firstName} {lastName}".Trim();
        return fullName.Length > 0 ? fullName : email ?? string.Empty;
    }

    public string DisplayName() => DisplayNameOf(FirstName, LastName, Email);
}
