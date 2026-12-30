using System.ComponentModel.DataAnnotations;

namespace Trislab.Modules.Identity.Services.Sso;

/// <summary>
/// Single sign-on (config section <c>"SsoOptions"</c>, ADR-015 of tl-product-ideas): the identity providers whose
/// ID tokens the API accepts. None by default: SSO is off until a provider is configured. The front end's BFF runs
/// the code flow with the same provider name and client id.
/// </summary>
public sealed class SsoOptions : IValidatableObject
{
    /// <summary>The providers by name (e.g. <c>entra</c>, <c>google</c>).</summary>
    public Dictionary<string, SsoProviderOptions> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The oldest ID token accepted, counted from its <c>iat</c>: the BFF sends it right after the code flow, so an
    /// older one is a replay.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "00:30:00")]
    public TimeSpan MaxTokenAge { get; set; } = TimeSpan.FromMinutes(10);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var (name, provider) in Providers)
        {
            if (provider.Authority is not { IsAbsoluteUri: true } authority
                || !string.Equals(authority.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            {
                yield return new ValidationResult(
                    $"SsoOptions:Providers:{name}:Authority must be an absolute https address.",
                    [nameof(Providers)]);
            }

            if (string.IsNullOrWhiteSpace(provider.ClientId))
            {
                yield return new ValidationResult($"SsoOptions:Providers:{name}:ClientId is required.", [nameof(Providers)]);
            }

            if (string.IsNullOrWhiteSpace(provider.SubjectClaim) || string.IsNullOrWhiteSpace(provider.EmailClaim)
                || string.IsNullOrWhiteSpace(provider.EmailVerifiedClaim))
            {
                yield return new ValidationResult(
                    $"SsoOptions:Providers:{name} needs its SubjectClaim, EmailClaim and EmailVerifiedClaim.",
                    [nameof(Providers)]);
            }
        }
    }
}

/// <summary>One identity provider.</summary>
public sealed class SsoProviderOptions
{
    /// <summary>
    /// The issuer, whose <c>/.well-known/openid-configuration</c> names its signing keys; e.g.
    /// <c>https://login.microsoftonline.com/{tenant id}/v2.0</c> for one Entra ID tenant.
    /// </summary>
    public Uri? Authority { get; set; }

    /// <summary>The client id registered with the provider: the ID token's audience.</summary>
    public string? ClientId { get; set; }

    /// <summary>The claim that names the user at the provider for good; Entra ID's <c>oid</c> is stable across apps.</summary>
    public string SubjectClaim { get; set; } = "sub";

    /// <summary>The claim with the user's e-mail address.</summary>
    public string EmailClaim { get; set; } = "email";

    /// <summary>
    /// The claim that is <c>true</c> when the provider verified the address (<c>email_verified</c>; Entra ID's
    /// optional claim <c>xms_edov</c>). A first sign-in links to an account only by a verified address.
    /// </summary>
    public string EmailVerifiedClaim { get; set; } = "email_verified";
}
