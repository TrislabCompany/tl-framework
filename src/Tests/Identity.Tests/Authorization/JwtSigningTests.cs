using System.ComponentModel.DataAnnotations;
using System.Diagnostics.Metrics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Trislab.Framework.Shared.Identity.Claims;
using Trislab.Modules.Identity;
using Trislab.Modules.Identity.Authorization.Jwt;
using Trislab.Modules.Identity.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using NSubstitute;

namespace Identity.Tests.Authorization;

/// <summary>
/// The signer setting (ADR-015 of tl-product-ideas): HS256 with one secret by default, RS256 with a key id when
/// another service has to validate tokens, earlier keys kept for rotation, and only the configured algorithm
/// accepted. Tokens are validated with the parameters the API itself uses.
/// </summary>
public sealed class JwtSigningTests
{
    private const string Issuer = "https://issuer.test";
    private const string Audience = "https://audience.test";
    private static readonly string Secret = new('s', 48);

    [Fact]
    public async Task Hs256_Token_Should_NameTheUser_WithSubAlone()
    {
        var options = Hs256(Secret);

        var token = await IssueAsync(options);
        var result = await ValidateAsync(token, options);

        result.IsValid.ShouldBeTrue(result.Exception?.Message);
        new ClaimsPrincipal(result.ClaimsIdentity).GetUserId().ShouldBe("user-1");
    }

    [Fact]
    public async Task Rs256_Token_Should_Validate_AndNameItsKey()
    {
        var options = Rs256(NewRsaPem(), "key-1");

        var token = await IssueAsync(options);
        var result = await ValidateAsync(token, options);

        result.IsValid.ShouldBeTrue(result.Exception?.Message);
        var header = new JwtSecurityTokenHandler().ReadJwtToken(token).Header;
        header.Alg.ShouldBe("RS256");
        header.Kid.ShouldBe("key-1");
    }

    [Fact]
    public async Task Hs256_Token_Should_BeRefused_When_Rs256IsConfigured()
    {
        // The classic switch: an HS256 token "signed" with the RSA public key, which anyone may hold.
        var privatePem = NewRsaPem();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privatePem);
        var forged = await IssueAsync(Hs256(rsa.ExportSubjectPublicKeyInfoPem()));

        var result = await ValidateAsync(forged, Rs256(privatePem, "key-1"));

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task PreviousKey_Should_StillValidate_UntilItIsRemoved()
    {
        var oldPem = NewRsaPem();
        var token = await IssueAsync(Rs256(oldPem, "old"));
        using var oldRsa = RSA.Create();
        oldRsa.ImportFromPem(oldPem);

        var rotated = Rs256(NewRsaPem(), "new", new JwtPreviousKey { KeyId = "old", Key = oldRsa.ExportSubjectPublicKeyInfoPem() });
        var removed = Rs256(NewRsaPem(), "new");

        (await ValidateAsync(token, rotated)).IsValid.ShouldBeTrue();
        (await ValidateAsync(token, removed)).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Options_Should_AcceptBothAlgorithms()
    {
        Errors(Hs256(Secret)).ShouldBeEmpty();
        Errors(Rs256(NewRsaPem(), "key-1")).ShouldBeEmpty();
    }

    [Fact]
    public void Options_Should_RefuseAnUnusableSigner()
    {
        Errors(new JwtOptions { Issuer = Issuer, Audience = Audience, SigningKey = Secret, Algorithm = "none" })
            .ShouldContain(e => e.Contains("HS256 or RS256", StringComparison.Ordinal));
        Errors(Rs256(NewRsaPem(), keyId: null)).ShouldContain(e => e.Contains("KeyId", StringComparison.Ordinal));
        Errors(Rs256(new string('x', 64), "key-1")).ShouldContain(e => e.Contains("RSA private key", StringComparison.Ordinal));
        Errors(Rs256(NewRsaPem(bits: 1024), "key-1")).ShouldContain(e => e.Contains("2048", StringComparison.Ordinal));
        Errors(Hs256(Secret, new JwtPreviousKey { KeyId = "old", Key = "short" }))
            .ShouldContain(e => e.Contains("'old'", StringComparison.Ordinal));
    }

    private static JwtOptions Hs256(string secret, params JwtPreviousKey[] previous) =>
        new() { Issuer = Issuer, Audience = Audience, SigningKey = secret, PreviousKeys = previous };

    private static JwtOptions Rs256(string pem, string? keyId, params JwtPreviousKey[] previous) =>
        new() { Issuer = Issuer, Audience = Audience, SigningKey = pem, Algorithm = "RS256", KeyId = keyId, PreviousKeys = previous };

    private static string NewRsaPem(int bits = 2048)
    {
        using var rsa = RSA.Create(bits);
        return rsa.ExportPkcs8PrivateKeyPem();
    }

    private static List<string> Errors(JwtOptions options) =>
        options.Validate(new ValidationContext(options)).Select(r => r.ErrorMessage ?? string.Empty).ToList();

    private static async Task<string> IssueAsync(JwtOptions options)
    {
        var meterFactory = Substitute.For<IMeterFactory>();
        meterFactory.Create(Arg.Any<MeterOptions>()).Returns(_ => new Meter(IdentityMetrics.MeterName));
        using var metrics = new IdentityMetrics(meterFactory);
        var service = new TokenService(Options.Create(options), NullLogger<TokenService>.Instance, metrics, TimeProvider.System);
        var (token, _) = await service.IssueAccessOnlyAsync("user-1", [new Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, "user-1")]);
        return token;
    }

    // The parameters the API validates with (ConfigureJwtBearerOptions), and the bearer handler's claim mapping.
    private static Task<Microsoft.IdentityModel.Tokens.TokenValidationResult> ValidateAsync(string token, JwtOptions options)
    {
        var bearer = new JwtBearerOptions();
        new ConfigureJwtBearerOptions(Options.Create(options), new ConfigurationBuilder().Build(), Substitute.For<IHostEnvironment>())
            .Configure(JwtBearerDefaults.AuthenticationScheme, bearer);
        var handler = new JsonWebTokenHandler { MapInboundClaims = bearer.MapInboundClaims };
        return handler.ValidateTokenAsync(token, bearer.TokenValidationParameters);
    }
}
