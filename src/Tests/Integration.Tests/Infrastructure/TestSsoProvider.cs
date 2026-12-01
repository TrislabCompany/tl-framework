using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Trislab.Modules.Identity.Services.Sso;

namespace Integration.Tests.Infrastructure;

/// <summary>
/// An identity provider for the tests: its key signs ID tokens, and the API and the BFF read its issuer and key from
/// <see cref="Configuration"/> instead of a discovery document.
/// </summary>
internal static class TestSsoProvider
{
    public const string Name = "test";

    /// <summary>A configured provider whose discovery document can't be read.</summary>
    public const string DownName = "down";
    public const string Issuer = "https://idp.test";
    public const string ClientId = "trislab-tests";
    public const string ClientSecret = "test-client-secret";

    private static readonly RsaSecurityKey Key = new(RSA.Create(2048)) { KeyId = "test-key" };

    public static OpenIdConnectConfiguration Configuration { get; } = CreateConfiguration();

    /// <summary>An ID token as the provider would issue it; every part can be changed to test a refusal.</summary>
    public static string IdToken(
        string subject,
        string? email,
        bool emailVerified = true,
        string audience = ClientId,
        DateTime? issuedAt = null,
        string? nonce = null,
        SecurityKey? signingKey = null)
    {
        var iat = issuedAt ?? DateTime.UtcNow;
        var claims = new Dictionary<string, object> { ["sub"] = subject, ["email_verified"] = emailVerified };
        if (email is not null)
        {
            claims["email"] = email;
        }

        if (nonce is not null)
        {
            claims["nonce"] = nonce;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            IssuedAt = iat,
            NotBefore = iat,
            Expires = iat.AddHours(1),
            Claims = claims,
            SigningCredentials = new SigningCredentials(signingKey ?? Key, SecurityAlgorithms.RsaSha256),
        });
    }

    /// <summary>A key the provider never published: its tokens must fail.</summary>
    public static SecurityKey ForeignKey() => new RsaSecurityKey(RSA.Create(2048)) { KeyId = "foreign" };

    private static OpenIdConnectConfiguration CreateConfiguration()
    {
        var configuration = new OpenIdConnectConfiguration
        {
            Issuer = Issuer,
            AuthorizationEndpoint = Issuer + "/authorize",
            TokenEndpoint = Issuer + "/token",
        };
        configuration.SigningKeys.Add(Key);
        return configuration;
    }

    /// <summary>The API's view of the provider's discovery document.</summary>
    public sealed class Metadata : ISsoMetadataSource
    {
        public Task<OpenIdConnectConfiguration> GetAsync(string provider, SsoProviderOptions options, CancellationToken ct) =>
            provider == DownName
                ? throw new InvalidOperationException("IDX20803: Unable to obtain configuration")
                : Task.FromResult(Configuration);
    }
}
