using Trislab.Framework.Core.Domain;

namespace Trislab.Modules.Identity.Domain;

/// <summary>
/// An ID token that already signed someone in, by its SHA-256, kept until the token expires. Inserting it is
/// atomic, so an ID token works once: one caught on its way can't sign in a second time. Global, because the
/// sign-in has no tenant yet.
/// </summary>
public sealed class UsedSsoToken : IGlobalEntity
{
    public string Id { get; private set; } = default!;
    public DateTime ExpiresOnUtc { get; private set; }

    private UsedSsoToken() { } // EF Core

    public static UsedSsoToken Create(string tokenHash, DateTime expiresOnUtc) =>
        new() { Id = tokenHash, ExpiresOnUtc = expiresOnUtc };
}
