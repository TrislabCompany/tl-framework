using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Identity.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Trislab.Modules.Identity.Services.Sso;

/// <summary>
/// Who an ID token names: the provider's subject, and the e-mail address with whether it is verified.
/// <see cref="ReplayKey"/> identifies the token for its single use, <see cref="ExpiresOnUtc"/> says how long to keep it.
/// </summary>
public sealed record SsoIdentity(string Subject, string? Email, bool EmailVerified, string ReplayKey, DateTime ExpiresOnUtc);

/// <summary>A provider's discovery document: its issuer and signing keys.</summary>
public interface ISsoMetadataSource
{
    Task<OpenIdConnectConfiguration> GetAsync(string provider, SsoProviderOptions options, CancellationToken ct);
}

/// <summary>
/// Reads each provider's <c>/.well-known/openid-configuration</c> over https, cached and refreshed by the
/// configuration manager, so a key rotation at the provider is picked up.
/// </summary>
internal sealed class OidcSsoMetadataSource(IHttpClientFactory httpClients) : ISsoMetadataSource
{
    public const string HttpClientName = "Trislab.Identity.Sso";

    private readonly ConcurrentDictionary<string, ConfigurationManager<OpenIdConnectConfiguration>> _managers =
        new(StringComparer.OrdinalIgnoreCase);

    public Task<OpenIdConnectConfiguration> GetAsync(string provider, SsoProviderOptions options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(options);
        var manager = _managers.GetOrAdd(provider, _ => new ConfigurationManager<OpenIdConnectConfiguration>(
            new Uri(options.Authority!, options.Authority!.AbsolutePath.TrimEnd('/') + "/.well-known/openid-configuration").ToString(),
            new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever(httpClients.CreateClient(HttpClientName)) { RequireHttps = true }));
        return manager.GetConfigurationAsync(ct);
    }
}

/// <summary>
/// Validates a provider's ID token: its signature by the provider's published keys with an asymmetric algorithm, its
/// issuer, its audience (our client id), its lifetime, and that it is fresh (<see cref="SsoOptions.MaxTokenAge"/>).
/// Null for any token that fails; a 503 when the provider's keys can't be read.
/// </summary>
public sealed partial class SsoTokenValidator(
    IOptions<SsoOptions> options,
    ISsoMetadataSource metadata,
    TimeProvider timeProvider,
    ILogger<SsoTokenValidator> logger)
{
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>What providers sign ID tokens with; never a shared secret, never <c>none</c>.</summary>
    private static readonly string[] Algorithms =
    [
        SecurityAlgorithms.RsaSha256, SecurityAlgorithms.RsaSha384, SecurityAlgorithms.RsaSha512,
        SecurityAlgorithms.RsaSsaPssSha256, SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.EcdsaSha384,
    ];

    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    public async Task<SsoIdentity?> ValidateAsync(string provider, string idToken, CancellationToken ct)
    {
        if (!options.Value.Providers.TryGetValue(provider, out var settings) || string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }

        OpenIdConnectConfiguration configuration;
        try
        {
            configuration = await metadata.GetAsync(provider, settings, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or IOException)
        {
            LogMetadataFailed(logger, ex, provider);
            throw new CustomException("the identity provider can't be reached", errors: null, HttpStatusCode.ServiceUnavailable)
                .Localized<IdentityResources>("Identity.SsoUnavailable");
        }

        var parameters = new TokenValidationParameters
        {
            ValidIssuer = configuration.Issuer,
            ValidAudience = settings.ClientId,
            IssuerSigningKeys = configuration.SigningKeys,
            ValidAlgorithms = Algorithms,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = ClockSkew,
        };

        var result = await _handler.ValidateTokenAsync(idToken, parameters).ConfigureAwait(false);
        if (!result.IsValid || result.SecurityToken is not JsonWebToken token)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (token.IssuedAt == DateTime.MinValue || token.IssuedAt > now + ClockSkew
            || now - token.IssuedAt > options.Value.MaxTokenAge + ClockSkew)
        {
            return null;
        }

        var subject = Claim(token, settings.SubjectClaim);
        if (string.IsNullOrWhiteSpace(subject))
        {
            return null;
        }

        return new SsoIdentity(
            subject,
            Claim(token, settings.EmailClaim),
            IsTrue(token, settings.EmailVerifiedClaim),
            ReplayKey(token),
            token.ValidTo);
    }

    /// <summary>
    /// The SHA-256 of what the provider signed (header and payload). Not of the whole token: a signature can be written
    /// in more than one base64url form, and every form of it must count as the same token.
    /// </summary>
    private static string ReplayKey(JsonWebToken token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token.EncodedHeader + "." + token.EncodedPayload)));

    private static string? Claim(JsonWebToken token, string name) =>
        token.TryGetPayloadValue<string>(name, out var value) ? value : null;

    private static bool IsTrue(JsonWebToken token, string name) =>
        (token.TryGetPayloadValue<bool>(name, out var flag) && flag)
        || (token.TryGetPayloadValue<string>(name, out var text) && string.Equals(text, "true", StringComparison.OrdinalIgnoreCase));

    [LoggerMessage(Level = LogLevel.Error, Message = "The keys of identity provider {Provider} can't be read; SSO with it is down")]
    private static partial void LogMetadataFailed(ILogger logger, Exception exception, string provider);
}
