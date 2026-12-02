using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
/// The backend-for-frontend building block (D-46 of tl-product-ideas). A front end's host adds it, and the browser
/// then holds only a session cookie: the BFF signs in through the API, keeps the tokens, refreshes them, revokes the
/// session at sign-out, and forwards <c>/api</c> with the session's bearer and the app's name.
/// </summary>
public static class BffExtensions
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
        BffSso.AddSso(services, configuration);
        return services;
    }

    /// <summary>
    /// Maps <c>/bff/session</c>, <c>/bff/logout</c>, single sign-on (<c>/bff/sso/{provider}/login</c> and its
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

        // After SSO, an account with an authenticator app gives its code, and a user with several tenants and no
        // default chooses one, as after a password sign-in.
        var choice = session is null ? sso.ReadChoice(context) : null;
        var twoFactorRequired = session is null && await sso.ReadPendingAsync(context).ConfigureAwait(false) is not null;
        return Results.Ok(new { isSignedIn = session is not null, tenantSelection = choice, twoFactorRequired });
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
        if (string.Equals(path, o.SsoRoute, StringComparison.OrdinalIgnoreCase)
            || (HttpMethods.IsPost(request.Method) && string.Equals(path, o.SsoLinkRoute, StringComparison.OrdinalIgnoreCase)))
        {
            // Only the BFF itself sends an ID token to either, after the code flow: from anyone else a token without
            // the flow's state, nonce and PKCE would become a session or a link.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!passThrough && string.Equals(path, o.RefreshRoute, StringComparison.OrdinalIgnoreCase))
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

        var isTokenRoute = !passThrough && HttpMethods.IsPost(request.Method)
            && o.TokenRoutes.Any(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase));
        var transformer = new BffTransformer(o, store, session?.AccessToken, passThrough, isTokenRoute, sessionId);

        var error = await forwarder.SendAsync(context, channel.ApiBaseAddress.ToString(), channel.Invoker,
            ForwarderRequestConfig.Empty, transformer, context.RequestAborted).ConfigureAwait(false);
        if (error != ForwarderError.None && !context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
        }
    }

    private static bool HasCsrfHeader(HttpContext context) =>
        context.Request.Headers.TryGetValue(BffDefaults.CsrfHeader, out var value) && !string.IsNullOrWhiteSpace(value);
}

/// <summary>The body of <c>POST /bff/sso/two-factor</c>.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Instantiated by minimal-API body binding")]
internal sealed record SsoTwoFactorRequest(string? Code);
