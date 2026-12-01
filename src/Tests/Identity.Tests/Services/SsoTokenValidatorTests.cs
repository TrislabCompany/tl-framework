using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Identity.Services.Sso;

namespace Identity.Tests.Services;

/// <summary>
/// The API's check of a provider's ID token: only an asymmetric signature by the provider's published keys, a 503 when
/// those keys can't be read, and one replay key for every encoding of the same signed token.
/// </summary>
public sealed class SsoTokenValidatorTests
{
    private const string Issuer = "https://idp.test";
    private const string ClientId = "app";
    private static readonly RsaSecurityKey RsaKey = new(RSA.Create(2048)) { KeyId = "rsa" };
    private static readonly SymmetricSecurityKey SharedKey = new(RandomNumberGenerator.GetBytes(32)) { KeyId = "shared" };

    [Fact]
    public async Task A_Token_Signed_By_The_Providers_Rsa_Key_Is_Valid()
    {
        var identity = await Validator().ValidateAsync("idp", Token(new SigningCredentials(RsaKey, SecurityAlgorithms.RsaSha256)), CancellationToken.None);

        identity.ShouldNotBeNull();
        identity.Subject.ShouldBe("user-1");
    }

    [Fact]
    public async Task A_Token_Signed_With_A_Shared_Secret_Is_Refused_Even_When_The_Key_Is_Published()
    {
        var identity = await Validator().ValidateAsync("idp", Token(new SigningCredentials(SharedKey, SecurityAlgorithms.HmacSha256)), CancellationToken.None);

        identity.ShouldBeNull();
    }

    [Fact]
    public async Task A_Provider_Whose_Keys_Cant_Be_Read_Is_A_503()
    {
        var validator = Validator(new FailingMetadata());

        var thrown = await Should.ThrowAsync<CustomException>(() =>
            validator.ValidateAsync("idp", Token(new SigningCredentials(RsaKey, SecurityAlgorithms.RsaSha256)), CancellationToken.None));

        thrown.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task The_Replay_Key_Is_The_Signed_Part_Only()
    {
        var token = Token(new SigningCredentials(RsaKey, SecurityAlgorithms.RsaSha256));
        var signed = token[..token.LastIndexOf('.', StringComparison.Ordinal)];

        var identity = await Validator().ValidateAsync("idp", token, CancellationToken.None);

        identity.ShouldNotBeNull();
        identity.ReplayKey.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(signed))));
    }

    private static SsoTokenValidator Validator(ISsoMetadataSource? metadata = null)
    {
        var options = new SsoOptions();
        options.Providers["idp"] = new SsoProviderOptions { Authority = new Uri(Issuer), ClientId = ClientId };
        return new SsoTokenValidator(Options.Create(options), metadata ?? new StaticMetadata(), TimeProvider.System, NullLogger<SsoTokenValidator>.Instance);
    }

    private static string Token(SigningCredentials credentials)
    {
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = ClientId,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddHours(1),
            Claims = new Dictionary<string, object> { ["sub"] = "user-1", ["email"] = "user@example.com", ["email_verified"] = true },
            SigningCredentials = credentials,
        });
    }

    private sealed class StaticMetadata : ISsoMetadataSource
    {
        public Task<OpenIdConnectConfiguration> GetAsync(string provider, SsoProviderOptions options, CancellationToken ct)
        {
            var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
            configuration.SigningKeys.Add(RsaKey);
            configuration.SigningKeys.Add(SharedKey);
            return Task.FromResult(configuration);
        }
    }

    private sealed class FailingMetadata : ISsoMetadataSource
    {
        public Task<OpenIdConnectConfiguration> GetAsync(string provider, SsoProviderOptions options, CancellationToken ct) =>
            throw new InvalidOperationException("IDX20803: Unable to obtain configuration");
    }
}
