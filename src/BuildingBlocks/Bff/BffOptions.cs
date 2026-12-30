using System.ComponentModel.DataAnnotations;

namespace Trislab.Framework.Bff;

/// <summary>
/// The backend-for-frontend of one front end (ADR-015 of tl-product-ideas), bound from the <c>Bff</c> section.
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
    ];

    /// <summary>
    /// Impersonation (ADR-015): the BFF keeps an impersonation's token in the session and hands it to another
    /// app with a one-time code. The routes of the start and the end are recognised, not just forwarded.
    /// </summary>
    public BffImpersonationOptions Impersonation { get; } = new();

    /// <summary>The endpoint that takes the front end's errors (<c>POST /bff/client-errors</c>), ADR-017.</summary>
    public BffClientErrorOptions ClientErrors { get; } = new();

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
        foreach (var (name, target) in Impersonation.Targets)
        {
            if (target.RedeemUrl is not { IsAbsoluteUri: true } redeem
                || (!string.Equals(redeem.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && !redeem.IsLoopback))
            {
                yield return new ValidationResult(
                    $"Bff:Impersonation:Targets:{name}:RedeemUrl must be an absolute https address (http only on localhost).", [nameof(Impersonation)]);
            }

            if (BffImpersonationOptions.NormalizeApp(target.App ?? name) is null)
            {
                yield return new ValidationResult($"Bff:Impersonation:Targets:{name} must name the app admin or dashboard.", [nameof(Impersonation)]);
            }
        }

        foreach (var origin in Impersonation.AllowedOrigins)
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)
                || uri.PathAndQuery != "/"
                || origin[^1] == '/')
            {
                yield return new ValidationResult(
                    $"Bff:Impersonation:AllowedOrigins: '{origin}' must be an origin (https://host[:port], no path).", [nameof(Impersonation)]);
            }
        }

        if (ClientErrors.MaxBodyBytes is < 256 or > 65_536)
        {
            yield return new ValidationResult("Bff:ClientErrors:MaxBodyBytes must be between 256 and 65536.", [nameof(ClientErrors)]);
        }

        if (ClientErrors.PerClientPerMinute < 1 || ClientErrors.TotalPerMinute < 1)
        {
            yield return new ValidationResult(
                "Bff:ClientErrors:PerClientPerMinute and TotalPerMinute must be at least 1.", [nameof(ClientErrors)]);
        }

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

/// <summary>
/// The front end's error reports (ADR-017): the browser posts an error to the BFF, which logs it with the app's name. The
/// endpoint is anonymous (a page that fails before sign-in is worth knowing about), so it needs the CSRF header, takes a
/// small body only, and is rate limited per client and in total.
/// </summary>
public sealed class BffClientErrorOptions
{
    /// <summary>The largest body the endpoint reads, in bytes; a larger one is a 413. Default 8192.</summary>
    public int MaxBodyBytes { get; set; } = 8192;

    /// <summary>The reports one client (by its address, kept in memory only) may send per minute. Default 10.</summary>
    public int PerClientPerMinute { get; set; } = 10;

    /// <summary>The reports all clients together may send per minute; more are a 429. Default 300.</summary>
    public int TotalPerMinute { get; set; } = 300;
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

/// <summary>Impersonation settings of a BFF (<c>Bff:Impersonation</c>).</summary>
public sealed class BffImpersonationOptions
{
    /// <summary>The API's start route. The BFF keeps the token it answers and never gives it to the browser.</summary>
    [Required]
    public string StartRoute { get; set; } = "/api/v1/identity/impersonation/start";

    /// <summary>The API's end route. The BFF answers it itself, and ends the impersonation in the API.</summary>
    [Required]
    public string EndRoute { get; set; } = "/api/v1/identity/impersonation/end";

    /// <summary>The API's handoff route. Closed to the browser (404): only the BFF asks, for a target it knows.</summary>
    [Required]
    public string HandoffRoute { get; set; } = "/api/v1/identity/impersonation/handoff";

    /// <summary>The API's redeem route. Closed to the browser (404): only the BFF redeems.</summary>
    [Required]
    public string RedeemRoute { get; set; } = "/api/v1/identity/impersonation/handoff/redeem";

    /// <summary>
    /// The apps this BFF can hand an impersonation to, by name (the admin console lists <c>dashboard</c>). A browser
    /// names a target; it never gives an address.
    /// </summary>
    public Dictionary<string, BffImpersonationTarget> Targets { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The origins whose pages may post a handoff code to this BFF (the admin console's, for the dashboard). Empty
    /// closes <c>/bff/impersonation/redeem</c> (404), which is the default: only a BFF that expects a handoff opens it.
    /// </summary>
    public IList<string> AllowedOrigins { get; } = [];

    /// <summary>Where the browser lands after a handoff (a local path).</summary>
    [Required]
    public string LandingPath { get; set; } = "/";

    /// <summary>Where it lands when the code was refused; <c>?impersonation=refused</c> is added (a local path).</summary>
    [Required]
    public string ErrorPath { get; set; } = "/";

    /// <summary>The name of an app (<c>admin</c> or <c>dashboard</c>), or null.</summary>
    internal static string? NormalizeApp(string? app)
    {
        if (string.Equals(app, "admin", StringComparison.OrdinalIgnoreCase))
        {
            return "admin";
        }

        return string.Equals(app, "dashboard", StringComparison.OrdinalIgnoreCase) ? "dashboard" : null;
    }
}

/// <summary>An app an impersonation can be handed to.</summary>
public sealed class BffImpersonationTarget
{
    /// <summary>The target BFF's redeem page, <c>https://dashboard.example.com/bff/impersonation/redeem</c>.</summary>
    public Uri? RedeemUrl { get; set; }

    /// <summary>The app the code is for (<c>admin</c> or <c>dashboard</c>); the target's name by default.</summary>
    public string? App { get; set; }
}
