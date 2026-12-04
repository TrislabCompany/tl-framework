using Trislab.Framework.Core.Domain;

namespace Trislab.Modules.Identity.Domain;

/// <summary>
/// A one-time code that hands a running impersonation to another app, kept by its SHA-256 (the code itself is never
/// stored). Bound to the grant and to the app that may redeem it; redeeming it is a conditional update, so it works
/// once. Global, like the grant: the redeeming app has no tenant yet.
/// </summary>
public sealed class ImpersonationHandoff : IGlobalEntity
{
    /// <summary>How long a code lives: long enough for a redirect, too short to be worth stealing.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    public string Id { get; private set; } = default!;
    public string GrantJti { get; private set; } = default!;
    public string App { get; private set; } = default!;
    public DateTime IssuedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? UsedAtUtc { get; internal set; }

    private ImpersonationHandoff() { } // EF Core

    public static ImpersonationHandoff Create(string codeHash, string grantJti, string app, DateTime issuedAtUtc) =>
        new()
        {
            Id = codeHash,
            GrantJti = grantJti,
            App = app,
            IssuedAtUtc = issuedAtUtc,
            ExpiresAtUtc = issuedAtUtc + Lifetime,
        };
}
