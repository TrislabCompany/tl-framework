using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Trislab.Modules.Identity.Authorization.Jwt;

/// <summary>
/// The keys that sign and validate access tokens, from <see cref="JwtOptions"/> (ADR-015 of tl-product-ideas):
/// <list type="bullet">
/// <item><b>HS256</b> (the default): one shared secret, <see cref="JwtOptions.SigningKey"/>. Enough while only this
/// API validates its own tokens.</item>
/// <item><b>RS256</b>: <see cref="JwtOptions.SigningKey"/> is an RSA private key in PEM; another service validates with
/// the public key alone. Every token names its key (<c>kid</c>).</item>
/// </list>
/// Rotation: the new key becomes <see cref="JwtOptions.SigningKey"/> and the old one moves to
/// <see cref="JwtOptions.PreviousKeys"/> until the last token it signed has expired. Only the configured algorithm
/// is accepted, so a token can't switch from one to the other.
/// </summary>
internal static class JwtSigningKeys
{
    public const string Hs256 = SecurityAlgorithms.HmacSha256;
    public const string Rs256 = SecurityAlgorithms.RsaSha256;
    public const int MinimumRsaKeySizeBits = 2048;

    private static readonly ConditionalWeakTable<JwtOptions, Keys> Cache = new();

    public static SigningCredentials SigningCredentials(JwtOptions options) => Get(options).Signing;

    public static IReadOnlyList<SecurityKey> ValidationKeys(JwtOptions options) => Get(options).Validation;

    /// <summary>The configured algorithm in its JWT form (<c>HS256</c> or <c>RS256</c>).</summary>
    public static string Algorithm(JwtOptions options) =>
        string.Equals(options.Algorithm, "RS256", StringComparison.OrdinalIgnoreCase) ? Rs256 : Hs256;

    /// <summary>Creates a key; throws when the value isn't one (a short secret, or not an RSA key in PEM).</summary>
    internal static SecurityKey CreateKey(string algorithm, string key, string? keyId)
    {
        if (algorithm == Rs256)
        {
            // The key holds the RSA instance for the life of the app (cached per options), so it is never disposed
            // on success; a key that fails the checks is.
#pragma warning disable CA2000
            var rsa = RSA.Create();
#pragma warning restore CA2000
            try
            {
                rsa.ImportFromPem(key);
                if (rsa.KeySize < MinimumRsaKeySizeBits)
                {
                    throw new CryptographicException($"The RSA key has {rsa.KeySize} bits; at least {MinimumRsaKeySizeBits} are needed.");
                }

                return new RsaSecurityKey(rsa) { KeyId = keyId };
            }
            catch
            {
                rsa.Dispose();
                throw;
            }
        }

        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)) { KeyId = keyId };
    }

    private static Keys Get(JwtOptions options) => Cache.GetValue(options, static o =>
    {
        var algorithm = Algorithm(o);
        var current = CreateKey(algorithm, o.SigningKey, string.IsNullOrWhiteSpace(o.KeyId) ? null : o.KeyId);
        var previous = o.PreviousKeys.Select(k => CreateKey(algorithm, k.Key, k.KeyId));
        return new Keys(new SigningCredentials(current, algorithm), [current, .. previous]);
    });

    private sealed record Keys(SigningCredentials Signing, IReadOnlyList<SecurityKey> Validation);
}
