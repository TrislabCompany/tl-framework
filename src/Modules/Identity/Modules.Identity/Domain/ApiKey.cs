using System.Security.Cryptography;
using System.Text;
using Trislab.Framework.Core.Domain;

namespace Trislab.Modules.Identity.Domain;

/// <summary>
/// An API key of a service account (ADR-015 of tl-product-ideas). The secret is shown once and only its SHA-256 hash is
/// stored: a key is 32 random bytes, so a hash can't be reversed or guessed and needs no salt. The public prefix
/// finds the row and names the key on screen.
/// </summary>
/// <remarks>
/// <see cref="IGlobalEntity"/>: a key is exchanged before any tenant is known, so the row is found by its prefix
/// across tenants. Every other query filters by <see cref="TenantId"/> itself.
/// </remarks>
public sealed class ApiKey : IGlobalEntity
{
    public const string KeyStart = "tlk_";
    public const int PrefixLength = 12;
    public const int MaxLifetimeDays = 365;

    private ApiKey()
    {
    }

    public Guid Id { get; private set; }
    public string TenantId { get; private set; } = default!;
    public string ServiceAccountId { get; private set; } = default!;
    public string Name { get; private set; } = default!;
    public string Prefix { get; private set; } = default!;
    public string SecretHash { get; private set; } = default!;
    public DateTime CreatedOnUtc { get; private set; }
    public string CreatedBy { get; private set; } = default!;
    public DateTime ExpiresAtUtc { get; private set; }
    // Written by the exchange with ExecuteUpdate, so two exchanges never race on the row.
    public DateTime? LastUsedAtUtc { get; init; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? RevokedBy { get; private set; }

    /// <summary>A new key and its secret (<c>tlk_&lt;prefix&gt;_&lt;random&gt;</c>), which the caller shows once.</summary>
    public static (ApiKey Key, string Secret) Create(
        string tenantId, string serviceAccountId, string name, DateTime nowUtc, DateTime expiresAtUtc, string createdBy)
    {
        var prefix = Convert.ToHexString(RandomNumberGenerator.GetBytes(PrefixLength / 2)).ToLowerInvariant();
        var secret = $"{KeyStart}{prefix}_{Base64Url(RandomNumberGenerator.GetBytes(32))}";
        var key = new ApiKey
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ServiceAccountId = serviceAccountId,
            Name = name,
            Prefix = prefix,
            SecretHash = Hash(secret),
            CreatedOnUtc = nowUtc,
            CreatedBy = createdBy,
            ExpiresAtUtc = expiresAtUtc,
        };
        return (key, secret);
    }

    /// <summary>The prefix of a presented key, or null when it isn't shaped like one.</summary>
    public static string? PrefixOf(string? presented)
    {
        if (presented is null
            || !presented.StartsWith(KeyStart, StringComparison.Ordinal)
            || presented.Length <= KeyStart.Length + PrefixLength + 1
            || presented[KeyStart.Length + PrefixLength] != '_')
        {
            return null;
        }

        return presented.Substring(KeyStart.Length, PrefixLength);
    }

    /// <summary>Whether the presented key is this one, compared in constant time.</summary>
    public bool Matches(string presented) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(SecretHash),
            Encoding.ASCII.GetBytes(Hash(presented)));

    public bool IsUsable(DateTime nowUtc) => RevokedAtUtc is null && ExpiresAtUtc > nowUtc;

    /// <summary>Why the presented key is refused (the audit's reason), or null when it may be exchanged.</summary>
    public string? RefusalOf(string presented, DateTime nowUtc)
    {
        if (!Matches(presented))
        {
            return "WrongSecret";
        }

        if (RevokedAtUtc is not null)
        {
            return "Revoked";
        }

        return ExpiresAtUtc <= nowUtc ? "Expired" : null;
    }

    public void Revoke(DateTime nowUtc, string revokedBy)
    {
        if (RevokedAtUtc is not null)
        {
            return;
        }

        RevokedAtUtc = nowUtc;
        RevokedBy = revokedBy;
    }

    internal static string Hash(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
