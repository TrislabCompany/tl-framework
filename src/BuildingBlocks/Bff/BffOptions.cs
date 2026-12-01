using System.ComponentModel.DataAnnotations;

namespace Trislab.Framework.Bff;

/// <summary>
/// The backend-for-frontend of one front end (D-46 of tl-product-ideas), bound from the <c>Bff</c> section.
/// </summary>
public sealed class BffOptions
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
}
