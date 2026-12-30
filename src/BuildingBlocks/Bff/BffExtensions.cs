using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Forwarder;

namespace Trislab.Framework.Bff;

/// <summary>Names the BFF shares with its front end and the API.</summary>
public static class BffDefaults
{
    /// <summary>The app the BFF names to the API; the API's app boundary reads it.</summary>
    public const string AppHeader = "X-Trislab-App";

    /// <summary>
    /// The antiforgery header every unsafe request of a browser session carries (any value). A cross-site form or
    /// script can't set it without a CORS preflight, which the BFF never answers; with the SameSite=Strict cookie
    /// it keeps cross-site requests out.
    /// </summary>
    public const string CsrfHeader = "X-CSRF";

    /// <summary>The session cookie: never readable by scripts, only over HTTPS, never sent cross-site.</summary>
    public static CookieOptions SessionCookie(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        Expires = expires,
    };
}

/// <summary>
/// The backend-for-frontend building block (ADR-015 of tl-product-ideas). A front end's host adds it, and the browser
/// then holds only a session cookie: the BFF signs in through the API, keeps the tokens, refreshes them, revokes the
/// session at sign-out, and forwards <c>/api</c> with the session's bearer and the app's name.
/// </summary>
public static partial class BffExtensions
{
    public static IServiceCollection AddTrislabBff(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<BffOptions>()
            .Bind(configuration.GetSection(BffOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpForwarder();
        services.AddDataProtection();
        services.AddDistributedMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(sp => new BffApiChannel(
            BffApiChannel.DefaultHandler(),
            sp.GetRequiredService<IOptions<BffOptions>>().Value.ApiBaseAddress!));
        services.TryAddSingleton<BffSessionStore>();
        services.TryAddSingleton<BffTokenService>();
        services.TryAddSingleton<BffClientErrors>();
        BffSso.AddSso(services, configuration);
        return services;
    }

    /// <summary>
    /// Maps <c>/bff/session</c>, <c>/bff/logout</c>, <c>/bff/client-errors</c> (the front end's errors, ADR-017), single sign-on (<c>/bff/sso/{provider}/login</c> and its
    /// callback) and the forwarding of <c>/api</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapTrislabBff(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/bff/session", SessionAsync).ExcludeFromDescription();
        endpoints.MapPost("/bff/logout", LogoutAsync).ExcludeFromDescription();
        endpoints.MapGet("/bff/sso/{provider}/login", SsoLogin).ExcludeFromDescription();
        endpoints.MapPost("/bff/sso/{provider}/login", SsoLoginFormAsync).ExcludeFromDescription();
        endpoints.MapPost("/bff/sso/{provider}/link", SsoLinkFormAsync).ExcludeFromDescription();
        endpoints.MapPost("/bff/sso/{provider}/callback", SsoCallbackAsync).ExcludeFromDescription();
        endpoints.MapPost("/bff/sso/two-factor", SsoTwoFactorAsync).ExcludeFromDescription();
        endpoints.MapPost("/bff/impersonation/handoff", ImpersonationHandoffAsync).ExcludeFromDescription();
        endpoints.MapPost("/bff/impersonation/redeem", ImpersonationRedeemAsync).ExcludeFromDescription();
        endpoints.MapPost(BffClientErrors.Route, (HttpContext context, BffClientErrors errors) => errors.HandleAsync(context))
            .ExcludeFromDescription();
        endpoints.Map("/api/{**rest}", ForwardAsync).ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> SessionAsync(
        HttpContext context, BffTokenService tokens, BffSsoSignIn sso, IOptions<BffOptions> options)
    {
        var sessionId = context.Request.Cookies[options.Value.CookieName];
        var session = sessionId is null ? null : await tokens.GetFreshAsync(sessionId, context.RequestAborted).ConfigureAwait(false);
        if (session is null && sessionId is not null)
        {
            context.Response.Cookies.Delete(options.Value.CookieName, BffDefaults.SessionCookie(null));
        }

        var impersonating = session?.Impersonation is not null;

        // After SSO, an account with an authenticator app gives its code, and a user with several tenants and no
        // default chooses one, as after a password sign-in.
        var choice = session is null ? sso.ReadChoice(context) : null;
        var twoFactorRequired = session is null && await sso.ReadPendingAsync(context).ConfigureAwait(false) is not null;
        return Results.Ok(new { isSignedIn = session is not null, impersonating, tenantSelection = choice, twoFactorRequired });
    }

    private static IResult SsoLogin(string provider, string? returnUrl, string? tenant, IOptions<BffOptions> options) =>
        StartSso(provider, returnUrl, tenant, invitation: null, options.Value);

    /// <summary>
    /// Starts a sign-in that accepts an invitation: the front end's accept page submits a form with <c>invitation</c>,
    /// so the token never sits in a URL (histories, logs, traces). The form is read by hand: a forged post can only
    /// start a provider's sign-in, which must then be the invited account's.
    /// </summary>
    private static async Task<IResult> SsoLoginFormAsync(HttpContext context, string provider, IOptions<BffOptions> options)
    {
        if (!context.Request.HasFormContentType)
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
        string? invitation = form["invitation"];
        if (string.IsNullOrEmpty(invitation) || !BffSso.IsInvitationToken(invitation))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The invitation is not an invitation token.");
        }

        return StartSso(provider, form["returnUrl"], tenant: null, invitation, options.Value);
    }

    /// <summary>
    /// Starts a flow that links the provider to the signed-in user's account: the front end's security page submits a
    /// form with <c>returnUrl</c>. The session cookie is SameSite=Strict, so a post from another site comes without it
    /// and is refused; the flow's encrypted state carries the session's id to the callback, which the provider's
    /// cross-site post reaches without the cookie.
    /// </summary>
    private static async Task<IResult> SsoLinkFormAsync(
        HttpContext context, string provider, BffTokenService tokens, IOptions<BffOptions> options)
    {
        if (!context.Request.HasFormContentType)
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var sessionId = context.Request.Cookies[options.Value.CookieName];
        if (sessionId is null || await tokens.GetFreshAsync(sessionId, context.RequestAborted).ConfigureAwait(false) is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign in first.");
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
        return StartSso(provider, form["returnUrl"], tenant: null, invitation: null, options.Value, linkSession: sessionId);
    }

    private static IResult StartSso(
        string provider, string? returnUrl, string? tenant, string? invitation, BffOptions options, string? linkSession = null)
    {
        if (BffSso.ProviderName(options, provider) is not { } name)
        {
            return Results.NotFound();
        }

        if (!string.IsNullOrEmpty(tenant) && !BffSso.IsTenantId(tenant))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The tenant is not a tenant id.");
        }

        var properties = new AuthenticationProperties { RedirectUri = BffSso.LocalOrRoot(returnUrl) };
        if (!string.IsNullOrWhiteSpace(tenant))
        {
            properties.Items[BffSso.TenantItem] = tenant;
        }

        if (invitation is not null)
        {
            properties.Items[BffSso.InvitationItem] = invitation;
        }

        if (linkSession is not null)
        {
            properties.Items[BffSso.LinkSessionItem] = linkSession;
        }

        return Results.Challenge(properties, [BffSso.SchemePrefix + name]);
    }

    private static async Task SsoCallbackAsync(HttpContext context, string provider, IOptions<BffOptions> options)
    {
        // The OIDC handler answers its own callback. A WebApplication adds the authentication middleware itself, which
        // then answers first; this endpoint does it for a host without it. Without a provider configured there are no
        // authentication services at all.
        var handlers = context.RequestServices.GetService<IAuthenticationHandlerProvider>();
        if (handlers is null
            || BffSso.ProviderName(options.Value, provider) is not { } name
            || await handlers.GetHandlerAsync(context, BffSso.SchemePrefix + name).ConfigureAwait(false) is not IAuthenticationRequestHandler handler
            || !await handler.HandleRequestAsync().ConfigureAwait(false))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
    }

    /// <summary>
    /// The authenticator code of an SSO sign-in that waits for it: the BFF sends the provider's ID token again, with the
    /// code. A wrong code may be typed again until the account locks out; the sign-in waits at most 5 minutes.
    /// </summary>
    private static async Task<IResult> SsoTwoFactorAsync(HttpContext context, BffSsoSignIn sso, SsoTwoFactorRequest body)
    {
        if (!HasCsrfHeader(context))
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The X-CSRF header is missing.");
        }

        if (await sso.ReadPendingAsync(context).ConfigureAwait(false) is not { } pending)
        {
            return Refused(StatusCodes.Status401Unauthorized, BffSso.ExpiredCode);
        }

        if (string.IsNullOrWhiteSpace(body?.Code))
        {
            return Refused(StatusCodes.Status400BadRequest, BffSso.TwoFactorRequiredCode);
        }

        var answer = await sso.ExchangeAsync(context, pending, body.Code).ConfigureAwait(false);
        var (outcome, choice) = await sso.ApplyAsync(context, pending, answer).ConfigureAwait(false);
        return outcome switch
        {
            BffSsoOutcome.SignedIn => Results.Ok(new { isSignedIn = true }),
            BffSsoOutcome.ChooseTenant => Results.Ok(new { isSignedIn = false, tenantSelection = choice }),
            _ => Refused(answer.StatusCode >= 400 ? answer.StatusCode : StatusCodes.Status401Unauthorized,
                answer.ErrorCode ?? BffSso.FailedCode),
        };
    }

    private static IResult Refused(int status, string code) =>
        Results.Problem(statusCode: status, title: "Single sign-on was refused.",
            extensions: new Dictionary<string, object?> { ["code"] = code });

    private static async Task<IResult> LogoutAsync(
        HttpContext context, BffTokenService tokens, BffSessionStore store, BffSsoSignIn sso, IOptions<BffOptions> options)
    {
        if (!HasCsrfHeader(context))
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The X-CSRF header is missing.");
        }

        var sessionId = context.Request.Cookies[options.Value.CookieName];
        if (sessionId is not null)
        {
            // A fresh access token, so the API takes the revoke; the refresh token dies with the session.
            var session = await tokens.GetFreshAsync(sessionId, context.RequestAborted).ConfigureAwait(false);
            if (session is not null)
            {
                // A running impersonation ends in the API first (its grant ends and the end is audited); an
                // impersonation-only session has no tokens of its own to revoke.
                await tokens.EndImpersonationAsync(session, context.RequestAborted).ConfigureAwait(false);
                await tokens.RevokeAsync(session, context.RequestAborted).ConfigureAwait(false);
            }

            await store.RemoveAsync(sessionId, context.RequestAborted).ConfigureAwait(false);
        }

        context.Response.Cookies.Delete(options.Value.CookieName, BffDefaults.SessionCookie(null));
        sso.ClearChoice(context);
        await sso.ClearPendingAsync(context).ConfigureAwait(false);
        return Results.NoContent();
    }

    private static async Task ForwardAsync(
        HttpContext context,
        IHttpForwarder forwarder,
        BffApiChannel channel,
        BffTokenService tokens,
        BffSessionStore store,
        IOptions<BffOptions> options)
    {
        var o = options.Value;
        var request = context.Request;

        // A caller that brings its own bearer is not a browser session: nothing of the session is added, and the
        // browser can't make it one (it never holds a token).
        var passThrough = request.Headers.Authorization.Count > 0;
        if (!passThrough && !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)
            && !HttpMethods.IsOptions(request.Method) && !HasCsrfHeader(context))
        {
            await Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The X-CSRF header is missing.")
                .ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        var path = request.Path.Value ?? string.Empty;
        if (IsRoute(path, o.SsoRoute)
            || (HttpMethods.IsPost(request.Method) && IsRoute(path, o.SsoLinkRoute)))
        {
            // Only the BFF itself sends an ID token to either, after the code flow: from anyone else a token without
            // the flow's state, nonce and PKCE would become a session or a link.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (IsRoute(path, o.Impersonation.RedeemRoute) || IsRoute(path, o.Impersonation.HandoffRoute))
        {
            // Only the BFF asks for a handoff code (for a target it knows) and redeems one: a redeem answers a token,
            // which the browser never gets.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!passThrough && IsRoute(path, o.RefreshRoute))
        {
            // The BFF refreshes; a browser session has no refresh token to send.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        string? sessionId = null;
        BffSession? session = null;
        if (!passThrough)
        {
            sessionId = request.Cookies[o.CookieName];
            if (sessionId is not null)
            {
                session = await tokens.GetFreshAsync(sessionId, context.RequestAborted).ConfigureAwait(false);
                if (session is null)
                {
                    context.Response.Cookies.Delete(o.CookieName, BffDefaults.SessionCookie(null));
                    sessionId = null;
                }
            }
        }

        var kind = BffRouteKind.Plain;
        if (!passThrough && HttpMethods.IsPost(request.Method))
        {
            if (IsRoute(path, o.Impersonation.EndRoute))
            {
                // The BFF ends the impersonation itself: the API's answer is the user's own tokens, which it never needs.
                await EndImpersonationAsync(context, tokens, store, o, sessionId, session).ConfigureAwait(false);
                return;
            }

            if (IsRoute(path, o.Impersonation.StartRoute))
            {
                kind = BffRouteKind.ImpersonationStart;
            }
            else if (o.TokenRoutes.Any(r => IsRoute(path, r)))
            {
                kind = BffRouteKind.Token;
            }
        }

        var transformer = new BffTransformer(
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger<BffTransformer>(), o, store, session, passThrough, kind, sessionId);

        var error = await forwarder.SendAsync(context, channel.ApiBaseAddress.ToString(), channel.Invoker,
            ForwarderRequestConfig.Empty, transformer, context.RequestAborted).ConfigureAwait(false);
        if (error != ForwarderError.None && !context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
        }
    }

    /// <summary>
    /// Whether a request path is a configured route. A trailing slash and the case do not matter: the API's routing
    /// ignores both, so a route the BFF recognises must too, or a variant would slip by.
    /// </summary>
    private static bool IsRoute(string path, string route) =>
        string.Equals(Canonical(path), Canonical(route), StringComparison.OrdinalIgnoreCase);

    /// <summary>Without a trailing slash, and with the API version segment (<c>v1</c>, <c>v1.0</c>, <c>V1</c>) as <c>v</c>.</summary>
    private static string Canonical(string path) => VersionSegment().Replace(path.TrimEnd('/'), "/api/v");

    [System.Text.RegularExpressions.GeneratedRegex("^/api/v[0-9]+(\\.[0-9]+)?(?=/)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex VersionSegment();

    private static async Task EndImpersonationAsync(
        HttpContext context, BffTokenService tokens, BffSessionStore store, BffOptions o, string? sessionId, BffSession? session)
    {
        if (sessionId is null || session?.Impersonation is null)
        {
            await Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "There is no impersonation to end.")
                .ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        if (!await tokens.EndImpersonationAsync(session, context.RequestAborted).ConfigureAwait(false))
        {
            // The API could not end it: it stays, so the user can try again (signing out ends it too).
            await Results.Problem(statusCode: StatusCodes.Status502BadGateway, title: "The impersonation could not be ended. Try again.")
                .ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        // A new id, like at the start: the id of an impersonation is worth nothing after it.
        await store.RemoveAsync(sessionId, context.RequestAborted).ConfigureAwait(false);
        var restored = !session.IsImpersonationOnly;
        if (restored)
        {
            var id = BffSessionStore.NewId();
            await store.SetAsync(id, session with { Impersonation = null }, context.RequestAborted).ConfigureAwait(false);
            context.Response.Cookies.Append(o.CookieName, id,
                BffDefaults.SessionCookie(new DateTimeOffset(session.RefreshTokenExpiresAtUtc, TimeSpan.Zero)));
        }
        else
        {
            context.Response.Cookies.Delete(o.CookieName, BffDefaults.SessionCookie(null));
        }

        await Results.Ok(new { restored }).ExecuteAsync(context).ConfigureAwait(false);
    }

    /// <summary>
    /// Hands the session's impersonation to another app of the product: answers a one-time code and the address of
    /// that app's redeem page, for the page to post to. The code is not a token, and the browser names a target, never
    /// an address.
    /// </summary>
    private static async Task<IResult> ImpersonationHandoffAsync(
        HttpContext context, BffTokenService tokens, IOptions<BffOptions> options, ImpersonationHandoffRequest? body)
    {
        if (!HasCsrfHeader(context))
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The X-CSRF header is missing.");
        }

        var o = options.Value;
        var sessionId = context.Request.Cookies[o.CookieName];
        var session = sessionId is null ? null : await tokens.GetFreshAsync(sessionId, context.RequestAborted).ConfigureAwait(false);
        if (session?.Impersonation is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "There is no impersonation to hand over.");
        }

        if (string.IsNullOrWhiteSpace(body?.Target) || !o.Impersonation.Targets.TryGetValue(body.Target, out var target) || target.RedeemUrl is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unknown target.");
        }

        var app = BffImpersonationOptions.NormalizeApp(target.App ?? body.Target)!;
        var handoff = await tokens.IssueHandoffAsync(session, app, context.RequestAborted).ConfigureAwait(false);
        return handoff is null
            ? Results.Problem(statusCode: StatusCodes.Status502BadGateway, title: "The impersonation could not be handed over.")
            : Results.Ok(new { url = target.RedeemUrl.ToString(), code = handoff.Code, expiresAt = handoff.ExpiresAtUtc });
    }

    /// <summary>
    /// The page the admin console posts a handoff code to (a form, so the browser navigates here): the BFF redeems the
    /// code with the API, keeps the impersonation in a new session of its own, sets its cookie and redirects. The
    /// request must come from an allowed origin; any other redeems nothing.
    /// </summary>
    private static async Task<IResult> ImpersonationRedeemAsync(
        HttpContext context, BffTokenService tokens, BffSessionStore store, IOptions<BffOptions> options)
    {
        var o = options.Value;
        if (o.Impersonation.AllowedOrigins.Count == 0)
        {
            return Results.NotFound();
        }

        // A browser names the page's origin on every cross-site post; one that names none, or another, is not the
        // admin console handing over, whatever the form carries.
        var origin = context.Request.Headers.Origin.ToString();
        if (!o.Impersonation.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The handoff did not come from an allowed origin.");
        }

        if (!context.Request.HasFormContentType)
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
        string? code = form["code"];
        var session = !string.IsNullOrEmpty(code) && IsHandoffCode(code)
            ? await tokens.RedeemHandoffAsync(code, context, context.RequestAborted).ConfigureAwait(false)
            : null;
        if (session is null)
        {
            return Results.Redirect(BffSso.LocalOrRoot(o.Impersonation.ErrorPath) + "?impersonation=refused");
        }

        // Whatever the browser was signed in as is replaced: its old session ends in the API, and the new id is new.
        if (context.Request.Cookies[o.CookieName] is { } previousId)
        {
            if (await store.GetAsync(previousId, context.RequestAborted).ConfigureAwait(false) is { } previous)
            {
                await tokens.EndImpersonationAsync(previous, context.RequestAborted).ConfigureAwait(false);
                await tokens.RevokeAsync(previous, context.RequestAborted).ConfigureAwait(false);
            }

            await store.RemoveAsync(previousId, context.RequestAborted).ConfigureAwait(false);
        }

        var sessionId = BffSessionStore.NewId();
        await store.SetAsync(sessionId, session, context.RequestAborted).ConfigureAwait(false);
        context.Response.Cookies.Append(o.CookieName, sessionId,
            BffDefaults.SessionCookie(new DateTimeOffset(session.RefreshTokenExpiresAtUtc, TimeSpan.Zero)));
        return Results.Redirect(BffSso.LocalOrRoot(o.Impersonation.LandingPath));
    }

    /// <summary>A handoff code is 43 URL-safe characters; anything else is not worth a call to the API.</summary>
    private static bool IsHandoffCode(string code) =>
        code.Length == 43 && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    internal static bool HasCsrfHeader(HttpContext context) =>
        context.Request.Headers.TryGetValue(BffDefaults.CsrfHeader, out var value) && !string.IsNullOrWhiteSpace(value);
}

/// <summary>The body of <c>POST /bff/sso/two-factor</c>.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Instantiated by minimal-API body binding")]
internal sealed record SsoTwoFactorRequest(string? Code);

[System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Instantiated by minimal-API body binding")]
internal sealed record ImpersonationHandoffRequest(string? Target);
