using Trislab.Framework.Core.Domain;

namespace Trislab.Modules.Identity.Domain;

/// <summary>
/// A provider the account's owner unlinked: a sign-in with it no longer links the account by its e-mail address, so a
/// removed sign-in stays removed. The owner links it again only while signed in (<c>POST /identity/sso-links</c>),
/// which lifts the block. One row per account and provider. Global, like the account and its logins.
/// </summary>
public sealed class SsoLinkBlock : IGlobalEntity
{
    public string UserId { get; private set; } = default!;

    /// <summary>The provider's name, in lower case.</summary>
    public string Provider { get; private set; } = default!;

    public DateTime CreatedOnUtc { get; private set; }

    private SsoLinkBlock() { } // EF Core

    public static SsoLinkBlock Create(string userId, string provider, DateTime nowUtc) =>
        new() { UserId = userId, Provider = provider, CreatedOnUtc = nowUtc };
}
