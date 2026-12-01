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
        return services;
    }

    /// <summary>Maps <c>/bff/session</c>, <c>/bff/logout</c> and the forwarding of <c>/api</c>.</summary>
    public static IEndpointRouteBuilder MapTrislabBff(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/bff/session", SessionAsync).ExcludeFromDescription();
        endpoints.MapPost("/bff/logout", LogoutAsync).ExcludeFromDescription();
        endpoints.Map("/api/{**rest}", ForwardAsync).ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> SessionAsync(
        HttpContext context, BffTokenService tokens, IOptions<BffOptions> options)
    {
        var sessionId = context.Request.Cookies[options.Value.CookieName];
        var session = sessionId is null ? null : await tokens.GetFreshAsync(sessionId, context.RequestAborted).ConfigureAwait(false);
        if (session is null && sessionId is not null)
        {
            context.Response.Cookies.Delete(options.Value.CookieName, BffDefaults.SessionCookie(null));
        }

        return Results.Ok(new { isSignedIn = session is not null });
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext context, BffTokenService tokens, BffSessionStore store, IOptions<BffOptions> options)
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
