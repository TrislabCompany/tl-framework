using System.ComponentModel.DataAnnotations;

namespace Trislab.Modules.Identity.Authorization.Jwt;

public class JwtOptions : IValidatableObject
{
    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;
    /// <summary>The shared secret (HS256), or the RSA private key in PEM (RS256). A secret: Key Vault in Azure.</summary>
    public string SigningKey { get; init; } = string.Empty;

    /// <summary><c>HS256</c> (the default) or <c>RS256</c>; see <see cref="JwtSigningKeys"/>.</summary>
    public string Algorithm { get; init; } = "HS256";

    /// <summary>The id of <see cref="SigningKey"/>, written into every token as <c>kid</c>. Required for RS256.</summary>
    public string? KeyId { get; init; }

    /// <summary>Earlier keys that still validate tokens, until the last token they signed has expired.</summary>
    public IReadOnlyList<JwtPreviousKey> PreviousKeys { get; init; } = [];

    public int AccessTokenMinutes { get; init; } = 30;
    public int RefreshTokenDays { get; init; } = 7;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrEmpty(SigningKey))
        {
            yield return new ValidationResult("No Key defined in JwtOptions config", [nameof(SigningKey)]);
        }

        var rs256 = string.Equals(Algorithm, "RS256", StringComparison.OrdinalIgnoreCase);
        if (!rs256 && !string.Equals(Algorithm, "HS256", StringComparison.OrdinalIgnoreCase))
        {
            yield return new ValidationResult("Algorithm must be HS256 or RS256.", [nameof(Algorithm)]);
        }

        if (!rs256 && !string.IsNullOrEmpty(SigningKey) && SigningKey.Length < 32)
        {
            yield return new ValidationResult("SigningKey must be at least 32 characters long.", [nameof(SigningKey)]);
        }

        if (rs256 && string.IsNullOrWhiteSpace(KeyId))
        {
            yield return new ValidationResult("KeyId is required with RS256, so a validator can pick the key.", [nameof(KeyId)]);
        }

        var algorithm = rs256 ? JwtSigningKeys.Rs256 : JwtSigningKeys.Hs256;
        if (rs256 && !string.IsNullOrEmpty(SigningKey) && KeyError(algorithm, SigningKey) is { } error)
        {
            yield return new ValidationResult($"SigningKey must be an RSA private key in PEM: {error}", [nameof(SigningKey)]);
        }

        foreach (var previous in PreviousKeys)
        {
            if (string.IsNullOrWhiteSpace(previous.KeyId) || string.IsNullOrEmpty(previous.Key))
            {
                yield return new ValidationResult("Every previous key needs a KeyId and a Key.", [nameof(PreviousKeys)]);
            }
            else if (PreviousKeyError(rs256, algorithm, previous.Key) is { } previousError)
            {
                yield return new ValidationResult($"Previous key '{previous.KeyId}' is not usable: {previousError}", [nameof(PreviousKeys)]);
            }
        }

        // Reject the sample "replace-with-..." placeholder: shipping it unchanged makes tokens
        // forgeable by anyone with repo access, so refuse to start rather than issue them.
        if (!string.IsNullOrEmpty(SigningKey) &&
            SigningKey.Contains("replace-with", StringComparison.OrdinalIgnoreCase))
        {
            yield return new ValidationResult(
                "SigningKey looks like a sample placeholder ('replace-with-…'). Set a real secret via environment variable or user-secrets before starting the host.",
                [nameof(SigningKey)]);
        }

        if (string.IsNullOrEmpty(Issuer))
        {
            yield return new ValidationResult("No Issuer defined in JwtOptions config", [nameof(Issuer)]);
        }

        if (string.IsNullOrEmpty(Audience))
        {
            yield return new ValidationResult("No Audience defined in JwtOptions config", [nameof(Audience)]);
        }
    }

    private static string? PreviousKeyError(bool rs256, string algorithm, string key)
    {
        if (rs256)
        {
            return KeyError(algorithm, key);
        }

        return key.Length < 32 ? "shorter than 32 characters" : null;
    }

    private static string? KeyError(string algorithm, string key)
    {
        try
        {
            JwtSigningKeys.CreateKey(algorithm, key, keyId: null);
            return null;
        }
        catch (Exception ex) when (ex is ArgumentException or System.Security.Cryptography.CryptographicException)
        {
            return ex.Message;
        }
    }
}

/// <summary>A key that no longer signs but still validates tokens (<see cref="JwtOptions.PreviousKeys"/>).</summary>
public sealed class JwtPreviousKey
{
    public string KeyId { get; init; } = string.Empty;

    /// <summary>The old secret (HS256), or the old RSA key in PEM (RS256; the public key is enough).</summary>
    public string Key { get; init; } = string.Empty;
}