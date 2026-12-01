using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;

namespace Trislab.Framework.Bff;

/// <summary>The tokens of one signed-in browser. They never leave the BFF.</summary>
public sealed record BffSession(
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresAtUtc,
    DateTime RefreshTokenExpiresAtUtc);

/// <summary>
/// Keeps the sessions in the distributed cache (Redis when configured, memory otherwise), encrypted with Data
/// Protection, under a random id that the session cookie carries. A session lives as long as its refresh token.
/// </summary>
public sealed class BffSessionStore(IDistributedCache cache, IDataProtectionProvider dataProtection, TimeProvider timeProvider)
{
    private const string KeyPrefix = "bff:session:";
    private readonly IDataProtector _protector = dataProtection.CreateProtector("Trislab.Framework.Bff.Session");

    /// <summary>A new session id: 256 random bits, URL-safe.</summary>
    public static string NewId() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public async Task<BffSession?> GetAsync(string id, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        var stored = await cache.GetAsync(KeyPrefix + id, ct).ConfigureAwait(false);
        if (stored is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<BffSession>(_protector.Unprotect(stored));
        }
        catch (CryptographicException)
        {
            // A key ring that changed or a value that was tampered with: no session.
            return null;
        }
    }

    public async Task SetAsync(string id, BffSession session, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(session);
        var payload = _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(session));
        var expires = new DateTimeOffset(DateTime.SpecifyKind(session.RefreshTokenExpiresAtUtc, DateTimeKind.Utc));
        if (expires <= timeProvider.GetUtcNow())
        {
            await RemoveAsync(id, ct).ConfigureAwait(false);
            return;
        }

        await cache.SetAsync(KeyPrefix + id, payload, new DistributedCacheEntryOptions { AbsoluteExpiration = expires }, ct)
            .ConfigureAwait(false);
    }

    public Task RemoveAsync(string id, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        return cache.RemoveAsync(KeyPrefix + id, ct);
    }
}
