using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Trislab.Framework.Bff;

/// <summary>
/// Single sign-on through the BFF (ADR-015 of tl-product-ideas): the OpenID Connect code flow with PKCE runs between
/// the BFF and the identity provider, and the provider's ID token goes to the API's <c>/token/sso</c>, which signs
/// the user in. Only the BFF calls that route; the browser only follows redirects and never sees a token.
/// </summary>
/// <remarks>
/// <para><c>GET /bff/sso/{provider}/login?returnUrl=/path&amp;tenant=acme</c> starts it. A form post to the same
/// address with <c>invitation</c> (and <c>returnUrl</c>) starts one that accepts an invitation; the token never sits in
/// a URL, and the flow's encrypted state carries it. The provider posts back to
/// <c>/bff/sso/{provider}/callback</c>, which must be registered with the provider as the redirect URI. The BFF host
/// must see the browser's scheme and host (forwarded headers) to build that address, and every replica must share a
/// persisted Data Protection key ring: the flow's state cookies are encrypted with it.</para>
/// <para>A form post to <c>/bff/sso/{provider}/link</c> (with <c>returnUrl</c>) from a signed-in browser links the
/// provider to the user's account instead of signing in: the BFF sends the ID token to the API's
/// <c>/identity/sso-links</c> with the user's own access token, then returns to <c>returnUrl</c>, with
/// <c>?ssoError=</c> when the API refused.</para>
/// <para>An account with an authenticator app gives its code after the provider's sign-in: <c>/bff/session</c>
/// answers <c>twoFactorRequired</c>, and the front end posts the code to <c>/bff/sso/two-factor</c>.</para>
/// </remarks>
public static partial class BffSso
{
    /// <summary>The authentication scheme of a provider: this prefix and the provider's name.</summary>
    public const string SchemePrefix = "bff-sso-";

    internal const string CorrelationScheme = "bff-sso";
    internal const string TenantItem = "tenant";
    internal const string InvitationItem = "invitation";
    internal const string LinkSessionItem = "linkSession";
    internal const string FailedCode = "Bff.SsoFailed";
    internal const string ExpiredCode = "Bff.SsoExpired";
    internal const string TwoFactorRequiredCode = "Identity.TwoFactorRequired";
    internal const string TwoFactorInvalidCode = "Identity.TwoFactorInvalid";
    internal static readonly TimeSpan StepLifetime = TimeSpan.FromMinutes(5);
    private static readonly string[] DefaultScopes = ["openid", "email"];

    /// <summary>The cookie that holds a pending tenant choice after SSO, for <c>/bff/session</c> to show.</summary>
    public static string ChoiceCookieName(BffOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.CookieName + "-choice";
    }

    /// <summary>The cookie that names a sign-in waiting for its authenticator code.</summary>
    public static string TwoFactorCookieName(BffOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.CookieName + "-2fa";
    }

    internal static void AddSso(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<BffSsoSignIn>();

        var providers = configuration.GetSection($"{BffOptions.SectionName}:Sso").GetChildren().Select(c => c.Key).ToList();
        if (providers.Count == 0)
        {
            return;
        }

        // The OIDC handler needs a sign-in scheme, but nothing ever signs in to it: the BFF answers the callback
        // itself with its own session.
        services.AddScoped<BffSsoEvents>();
        var authentication = services.AddAuthentication().AddCookie(CorrelationScheme);
        foreach (var name in providers)
        {
            authentication.AddOpenIdConnect(SchemePrefix + name, _ => { });
            services.AddOptions<OpenIdConnectOptions>(SchemePrefix + name)
                .Configure<IOptions<BffOptions>>((o, bff) => Configure(o, name, bff.Value));
        }
    }

    internal static string? ProviderName(BffOptions options, string provider) =>
        options.Sso.Keys.FirstOrDefault(k => string.Equals(k, provider, StringComparison.OrdinalIgnoreCase));

    internal static string ProviderOfScheme(string scheme) => scheme[SchemePrefix.Length..];

    /// <summary>A path on this host only: an open redirect would send a fresh sign-in anywhere.</summary>
    internal static string LocalOrRoot(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && returnUrl[0] == '/'
            && (returnUrl.Length == 1 || (returnUrl[1] != '/' && returnUrl[1] != '\\'))
            && !returnUrl.Contains('\\', StringComparison.Ordinal)
            && !returnUrl.Any(char.IsControl)
                ? returnUrl
                : "/";

    /// <summary>A tenant id as the API knows them; anything else never becomes a header.</summary>
    internal static bool IsTenantId(string tenant) => TenantIdPattern().IsMatch(tenant);

    /// <summary>An invitation token is base64url; anything else is refused before the flow starts.</summary>
    internal static bool IsInvitationToken(string invitation) => InvitationPattern().IsMatch(invitation);

    internal static string ErrorUrl(BffOptions options, string code) => WithError(LocalOrRoot(options.SsoErrorPath), code);

    /// <summary>A local path with <c>ssoError=</c> added to its query, before any fragment.</summary>
    internal static string WithError(string path, string code)
    {
        var hash = path.IndexOf('#', StringComparison.Ordinal);
        var fragment = hash < 0 ? string.Empty : path[hash..];
        path = hash < 0 ? path : path[..hash];
        var separator = path.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        return new StringBuilder(path).Append(separator).Append("ssoError=").Append(Uri.EscapeDataString(code)).Append(fragment).ToString();
    }

    private static void Configure(OpenIdConnectOptions o, string name, BffOptions bff)
    {
        var provider = bff.Sso[name];
        o.Authority = provider.Authority?.ToString();
        o.ClientId = provider.ClientId;
        o.ClientSecret = provider.ClientSecret;
        o.ResponseType = OpenIdConnectResponseType.Code;
        o.ResponseMode = OpenIdConnectResponseMode.FormPost;
        o.UsePkce = true;
        o.CallbackPath = $"/bff/sso/{name}/callback";
        o.SignInScheme = CorrelationScheme;
        o.SaveTokens = false;
        o.MapInboundClaims = false;
        o.GetClaimsFromUserInfoEndpoint = false;
        o.Scope.Clear();
        foreach (var scope in provider.Scopes.Count > 0 ? provider.Scopes : DefaultScopes)
        {
            o.Scope.Add(scope);
        }

        o.EventsType = typeof(BffSsoEvents);
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex TenantIdPattern();

    [GeneratedRegex("^[A-Za-z0-9_-]{16,256}$", RegexOptions.CultureInvariant)]
    private static partial Regex InvitationPattern();
}

/// <summary>What the API answered to an SSO sign-in: a session, a tenant choice, or its status and error code.</summary>
public sealed record BffSsoAnswer(BffSession? Session, JsonElement? TenantChoice, string? ErrorCode, int StatusCode = 200);

/// <summary>
/// A sign-in that waits for its authenticator code: the provider's ID token, and the invitation it accepts, stay in the
/// BFF meanwhile.
/// </summary>
internal sealed record BffSsoPending(string Provider, string IdToken, string? Tenant, string? Invitation = null);

/// <summary>How an SSO answer ended for the browser.</summary>
internal enum BffSsoOutcome
{
    SignedIn,
    ChooseTenant,
    TwoFactorRequired,
    Failed,
}

/// <summary>
/// Turns the API's answer to an SSO sign-in into the browser's state: a new session, a tenant choice (an encrypted
/// cookie, 5 minutes), or a sign-in that waits for its authenticator code. The waiting sign-in, with the provider's
/// ID token, stays in the distributed cache, encrypted; the browser only holds a random id for it.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Instantiated by DI (AddSso)")]
internal sealed class BffSsoSignIn(
    IOptions<BffOptions> options,
    BffTokenService tokens,
    BffSessionStore sessions,
    IDistributedCache cache,
    IDataProtectionProvider dataProtection,
    TimeProvider timeProvider)
{
    private const string PendingPrefix = "bff:sso-2fa:";
    private readonly IDataProtector _pending = dataProtection.CreateProtector("Trislab.Framework.Bff.SsoTwoFactor");
    private readonly ITimeLimitedDataProtector _choice =
        dataProtection.CreateProtector("Trislab.Bff.SsoTenantChoice").ToTimeLimitedDataProtector();

    private BffOptions Options => options.Value;

    private string ChoiceCookieName => BffSso.ChoiceCookieName(Options);

    private string TwoFactorCookieName => BffSso.TwoFactorCookieName(Options);

    /// <summary>
    /// Links the provider to the account of the session that started the flow; null when linked, else the error code.
    /// The session must still be alive: one that ended meanwhile links nothing.
    /// </summary>
    public async Task<string?> LinkAsync(HttpContext http, string sessionId, string provider, string idToken)
    {
        ArgumentNullException.ThrowIfNull(http);
        if (await tokens.GetFreshAsync(sessionId, http.RequestAborted).ConfigureAwait(false) is not { } session)
        {
            return BffSso.ExpiredCode;
        }

        return await tokens.LinkSsoAsync(session, provider, idToken, http, http.RequestAborted).ConfigureAwait(false);
    }

    public Task<BffSsoAnswer> ExchangeAsync(HttpContext http, BffSsoPending pending, string? twoFactorCode) =>
        tokens.ExchangeSsoAsync(pending.Provider, pending.IdToken, pending.Tenant, twoFactorCode, pending.Invitation, http, http.RequestAborted);

    /// <summary>Applies the answer to the browser; the pending sign-in is kept only while a code is still wanted.</summary>
    public async Task<(BffSsoOutcome Outcome, JsonElement? Choice)> ApplyAsync(HttpContext http, BffSsoPending pending, BffSsoAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(answer);
        var ct = http.RequestAborted;

        if (answer.Session is { } session)
        {
            // A new id for every sign-in: a session id known before is worth nothing after.
            var sessionId = BffSessionStore.NewId();
            await sessions.SetAsync(sessionId, session, ct).ConfigureAwait(false);
            if (http.Request.Cookies[Options.CookieName] is { } previous)
            {
                await sessions.RemoveAsync(previous, ct).ConfigureAwait(false);
            }

            http.Response.Cookies.Append(Options.CookieName, sessionId,
                BffDefaults.SessionCookie(new DateTimeOffset(session.RefreshTokenExpiresAtUtc, TimeSpan.Zero)));
            ClearChoice(http);
            await ClearPendingAsync(http).ConfigureAwait(false);
            return (BffSsoOutcome.SignedIn, null);
        }

        if (answer.TenantChoice is { } choice)
        {
            // The user has several tenants: the front end reads the list from /bff/session and posts the choice to
            // /token/select, as after a password sign-in.
            http.Response.Cookies.Append(ChoiceCookieName, _choice.Protect(choice.GetRawText(), BffSso.StepLifetime),
                BffDefaults.SessionCookie(timeProvider.GetUtcNow().Add(BffSso.StepLifetime)));
            await ClearPendingAsync(http).ConfigureAwait(false);
            return (BffSsoOutcome.ChooseTenant, choice);
        }

        if (answer.ErrorCode == BffSso.TwoFactorRequiredCode)
        {
            await SavePendingAsync(http, pending).ConfigureAwait(false);
            return (BffSsoOutcome.TwoFactorRequired, null);
        }

        // A wrong code may be typed again; any other refusal ends the sign-in.
        if (answer.ErrorCode != BffSso.TwoFactorInvalidCode)
        {
            await ClearPendingAsync(http).ConfigureAwait(false);
        }

        return (BffSsoOutcome.Failed, null);
    }

    /// <summary>The pending tenant choice of this browser, or null.</summary>
    public JsonElement? ReadChoice(HttpContext http)
    {
        var cookie = http.Request.Cookies[ChoiceCookieName];
        if (string.IsNullOrEmpty(cookie))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(_choice.Unprotect(cookie));
            return document.RootElement.Clone();
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
        {
            return null;
        }
    }

    public void ClearChoice(HttpContext http)
    {
        if (http.Request.Cookies.ContainsKey(ChoiceCookieName))
        {
            http.Response.Cookies.Delete(ChoiceCookieName, BffDefaults.SessionCookie(null));
        }
    }

    /// <summary>The sign-in that waits for its authenticator code, or null.</summary>
    public async Task<BffSsoPending?> ReadPendingAsync(HttpContext http)
    {
        var id = http.Request.Cookies[TwoFactorCookieName];
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var stored = await cache.GetAsync(PendingPrefix + id, http.RequestAborted).ConfigureAwait(false);
        if (stored is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<BffSsoPending>(_pending.Unprotect(stored));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return null;
        }
    }

    public async Task ClearPendingAsync(HttpContext http)
    {
        if (http.Request.Cookies[TwoFactorCookieName] is { Length: > 0 } id)
        {
            await cache.RemoveAsync(PendingPrefix + id, http.RequestAborted).ConfigureAwait(false);
            http.Response.Cookies.Delete(TwoFactorCookieName, BffDefaults.SessionCookie(null));
        }
    }

    private async Task SavePendingAsync(HttpContext http, BffSsoPending pending)
    {
        // Already waiting under this browser's id (a second "required" answer): keep it.
        if (http.Request.Cookies[TwoFactorCookieName] is { Length: > 0 } existing
            && await cache.GetAsync(PendingPrefix + existing, http.RequestAborted).ConfigureAwait(false) is not null)
        {
            return;
        }

        var id = BffSessionStore.NewId();
        var expires = timeProvider.GetUtcNow().Add(BffSso.StepLifetime);
        await cache.SetAsync(PendingPrefix + id, _pending.Protect(JsonSerializer.SerializeToUtf8Bytes(pending)),
            new DistributedCacheEntryOptions { AbsoluteExpiration = expires }, http.RequestAborted).ConfigureAwait(false);
        http.Response.Cookies.Append(TwoFactorCookieName, id, BffDefaults.SessionCookie(expires));
    }
}

/// <summary>
/// The OIDC handler's events for every provider: a valid ID token goes to the API, which signs the user in; a failed
/// flow is logged (without personal data) and lands on <see cref="BffOptions.SsoErrorPath"/>.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Instantiated by DI as the OIDC handler's EventsType")]
internal sealed partial class BffSsoEvents(
    BffSsoSignIn signIn,
    IOptions<BffOptions> options,
    ILogger<BffSsoEvents> logger) : OpenIdConnectEvents
{
    /// <summary>
    /// The provider answers with a form post only (<c>response_mode=form_post</c>): a code in a URL would end up in
    /// histories and logs, so a callback by GET is refused, whatever its state.
    /// </summary>
    public override Task MessageReceived(MessageReceivedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!HttpMethods.IsPost(context.Request.Method))
        {
            context.Fail("The provider's answer must be a form post.");
        }

        return Task.CompletedTask;
    }

    public override async Task TokenValidated(TokenValidatedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var http = context.HttpContext;
        context.HandleResponse();

        var idToken = context.TokenEndpointResponse?.IdToken ?? context.ProtocolMessage?.IdToken;
        string? tenant = null;
        string? invitation = null;
        string? linkSession = null;
        context.Properties?.Items.TryGetValue(BffSso.TenantItem, out tenant);
        context.Properties?.Items.TryGetValue(BffSso.LinkSessionItem, out linkSession);
        context.Properties?.Items.TryGetValue(BffSso.InvitationItem, out invitation);
        var returnUrl = BffSso.LocalOrRoot(context.Properties?.RedirectUri);
        if (idToken is null)
        {
            http.Response.Redirect(BffSso.ErrorUrl(options.Value, BffSso.FailedCode));
            return;
        }

        if (linkSession is not null)
        {
            var refused = await signIn.LinkAsync(http, linkSession, BffSso.ProviderOfScheme(context.Scheme.Name), idToken).ConfigureAwait(false);
            http.Response.Redirect(refused is null ? returnUrl : BffSso.WithError(returnUrl, refused));
            return;
        }

        var pending = new BffSsoPending(BffSso.ProviderOfScheme(context.Scheme.Name), idToken, tenant, invitation);
        var answer = await signIn.ExchangeAsync(http, pending, twoFactorCode: null).ConfigureAwait(false);
        var (outcome, _) = await signIn.ApplyAsync(http, pending, answer).ConfigureAwait(false);
        http.Response.Redirect(outcome == BffSsoOutcome.Failed
            ? BffSso.ErrorUrl(options.Value, answer.ErrorCode ?? BffSso.FailedCode)
            : returnUrl);
    }

    public override Task RemoteFailure(RemoteFailureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The provider's own error code only: its description may name the user.
        var error = context.Failure?.Data["error"] as string ?? context.Failure?.GetType().Name ?? "unknown";
        LogFlowFailed(logger, context.Scheme.Name, error);
        context.HandleResponse();
        context.Response.Redirect(BffSso.ErrorUrl(options.Value, BffSso.FailedCode));
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The SSO flow of {Scheme} failed: {Error}")]
    private static partial void LogFlowFailed(ILogger logger, string scheme, string error);
}
