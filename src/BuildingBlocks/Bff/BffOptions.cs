using System.ComponentModel.DataAnnotations;

namespace Trislab.Framework.Bff;

/// <summary>
/// The backend-for-frontend of one front end (D-46 of tl-product-ideas), bound from the <c>Bff</c> section.
/// </summary>
public sealed class BffOptions : IValidatableObject
{
    public const string SectionName = "Bff";

    /// <summary>The API the BFF forwards <c>/api</c> to, e.g. <c>http://api:8080/</c>. Required.</summary>
    [Required]
    public Uri? ApiBaseAddress { get; set; }

    /// <summary>
    /// The app this BFF serves (<c>admin</c>, <c>dashboard</c>), sent as <c>X-Trislab-App</c> on every request
    /// to the API. The browser's own value is never forwarded. Empty for a single-tenant webapp.
    /// </summary>
    public string? App { get; set; }

    /// <summary>
    /// The session cookie's name. The <c>__Host-</c> prefix makes the browser keep it to this host, on HTTPS, for
    /// every path.
    /// </summary>
    [Required]
    public string CookieName { get; set; } = "__Host-bff";

    /// <summary>How long before the access token expires the BFF refreshes it.</summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:10:00")]
    public TimeSpan RefreshBeforeExpiry { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The API routes whose answer carries tokens (sign-in, tenant choice and switch, impersonation). The BFF keeps
    /// the tokens in the session and answers the browser without them.
    /// </summary>
    public IList<string> TokenRoutes { get; } =
    [
        "/api/v1/identity/token/issue",
        "/api/v1/identity/token/select",
        "/api/v1/identity/token/switch",
        "/api/v1/identity/impersonation/start",
        "/api/v1/identity/impersonation/end",
    ];

    /// <summary>The API's refresh route: the BFF refreshes, so a browser session never calls it.</summary>
    [Required]
    public string RefreshRoute { get; set; } = "/api/v1/identity/token/refresh";

    /// <summary>The API's route that revokes one of the caller's sessions; <c>{0}</c> is the session id.</summary>
    [Required]
    public string RevokeSessionRoute { get; set; } = "/api/v1/identity/sessions/{0}";

    /// <summary>
    /// The identity providers for single sign-on, by name; none by default. Each name must match a provider of the
    /// API's <c>SsoOptions:Providers</c>, with the same client id.
    /// </summary>
    public Dictionary<string, BffSsoProvider> Sso { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The API's SSO sign-in route, which takes the provider's ID token. Only the BFF calls it: forwarded from anyone
    /// else, it answers 404, so an ID token never becomes a session without the code flow.
    /// </summary>
    [Required]
    public string SsoRoute { get; set; } = "/api/v1/identity/token/sso";

    /// <summary>
    /// The API's route that links a provider to the signed-in user's account, with the provider's ID token. Like
    /// <see cref="SsoRoute"/>, only the BFF posts to it, after the code flow; a post forwarded from anyone else
    /// answers 404. Its <c>GET</c> (the user's linked sign-ins) and <c>DELETE</c> pass through.
    /// </summary>
    [Required]
    public string SsoLinkRoute { get; set; } = "/api/v1/identity/sso-links";

    /// <summary>Where a failed SSO sign-in lands, with <c>?ssoError=</c> and the API's error code; a local path.</summary>
    [Required]
    public string SsoErrorPath { get; set; } = "/";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var (name, provider) in Sso)
        {
            if (provider.Authority is not { IsAbsoluteUri: true } authority
                || !string.Equals(authority.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            {
                yield return new ValidationResult($"Bff:Sso:{name}:Authority must be an absolute https address.", [nameof(Sso)]);
            }

            if (string.IsNullOrWhiteSpace(provider.ClientId) || string.IsNullOrWhiteSpace(provider.ClientSecret))
            {
                yield return new ValidationResult($"Bff:Sso:{name} needs its ClientId and ClientSecret.", [nameof(Sso)]);
            }

            if (provider.Scopes.Count > 0 && !provider.Scopes.Contains("openid"))
            {
                yield return new ValidationResult($"Bff:Sso:{name}:Scopes must include openid.", [nameof(Sso)]);
            }
        }
    }
}

/// <summary>One identity provider of the BFF's single sign-on: a confidential client with the code flow and PKCE.</summary>
public sealed class BffSsoProvider
{
    /// <summary>
    /// The issuer, e.g. <c>https://login.microsoftonline.com/{tenant id}/v2.0</c>: one Entra ID tenant per provider.
    /// The multi-tenant authorities (<c>common</c>, <c>organizations</c>) fail the issuer check on purpose.
    /// </summary>
    public Uri? Authority { get; set; }

    /// <summary>The client id registered with the provider.</summary>
    public string? ClientId { get; set; }

    /// <summary>The client secret: a secret, from Key Vault in Azure.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>
    /// The scopes to ask for; empty means <c>openid email</c>, all the sign-in needs. The ID token needs <c>openid</c>, and the
    /// e-mail address <c>email</c>.
    /// </summary>
    public IList<string> Scopes { get; } = [];
}
