using System.Net.Mime;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Yarp.ReverseProxy.Forwarder;

namespace Trislab.Framework.Bff;

/// <summary>
/// Shapes one forwarded request: the session's access token as the bearer, the BFF's own app, no browser cookie;
/// and on a token route, keeps the answer's tokens in a new session and sends the browser the rest.
/// </summary>
/// <summary>What the BFF does with the answer of a route it forwards.</summary>
internal enum BffRouteKind
{
    /// <summary>Nothing: the answer goes to the browser as it is.</summary>
    Plain,

    /// <summary>A sign-in, tenant choice or switch: the tokens of the answer become a new session.</summary>
    Token,

    /// <summary>An impersonation start: the access token of the answer joins the session, as its impersonation.</summary>
    ImpersonationStart,
}

internal sealed partial class BffTransformer(
    ILogger logger,
    BffOptions options,
    BffSessionStore store,
    BffSession? session,
    bool passThrough,
    BffRouteKind kind,
    string? previousSessionId) : HttpTransformer
{
    private static readonly string[] TokenFields = ["accessToken", "refreshToken", "accessTokenExpiresAt", "refreshTokenExpiresAt"];

    public override async ValueTask TransformRequestAsync(
        HttpContext httpContext, HttpRequestMessage proxyRequest, string destinationPrefix, CancellationToken cancellationToken)
    {
        await base.TransformRequestAsync(httpContext, proxyRequest, destinationPrefix, cancellationToken).ConfigureAwait(false);

        // The session cookie is the BFF's; the API never sees it, nor the browser's word for the app.
        proxyRequest.Headers.Remove("Cookie");
        proxyRequest.Headers.Remove(BffDefaults.CsrfHeader);
        proxyRequest.Headers.Remove(BffDefaults.AppHeader);
        if (!string.IsNullOrWhiteSpace(options.App))
        {
            proxyRequest.Headers.TryAddWithoutValidation(BffDefaults.AppHeader, options.App);
        }

        // The BFF reads these answers (to keep their tokens, or to strip them), so it needs plain JSON: the API would
        // compress what the browser accepts, and a compressed body cannot be parsed. Other answers stay compressed.
        if (ReadsAnswer(httpContext.Request.Method))
        {
            proxyRequest.Headers.Remove("Accept-Encoding");
        }

        // A caller with its own bearer (a script, a machine) keeps it; a browser gets its session's.
        if (!passThrough)
        {
            proxyRequest.Headers.Authorization = session is null
                ? null
                : new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.Bearer);
        }
    }

    public override async ValueTask<bool> TransformResponseAsync(
        HttpContext httpContext, HttpResponseMessage? proxyResponse, CancellationToken cancellationToken)
    {
        await base.TransformResponseAsync(httpContext, proxyResponse, cancellationToken).ConfigureAwait(false);

        // Defence in depth: a route the BFF does not recognise (another spelling of it) still never lets a token of a
        // POST answer through to the browser; the tokens are stripped, and nothing becomes a session.
        var strip = kind == BffRouteKind.Plain && ReadsAnswer(httpContext.Request.Method);
        if ((kind == BffRouteKind.Plain && !strip) || proxyResponse is null)
        {
            return true;
        }

        var success = proxyResponse.IsSuccessStatusCode;
        var encoded = proxyResponse.Content.Headers.ContentEncoding.Any(e => !string.Equals(e, "identity", StringComparison.OrdinalIgnoreCase));
        var isJson = proxyResponse.Content.Headers.ContentType?.MediaType is { } mediaType
            && mediaType.Contains("json", StringComparison.OrdinalIgnoreCase);

        // Fail closed: an answer the BFF cannot read may hold tokens, so the browser gets an error, never the raw body.
        // An encoded answer is unreadable, on any status and any type. A token route's success answer must be JSON.
        if (encoded || (success && !isJson && kind != BffRouteKind.Plain && await HasBodyAsync(proxyResponse, cancellationToken).ConfigureAwait(false)))
        {
            return await RefuseAsync(httpContext, proxyResponse, encoded, cancellationToken).ConfigureAwait(false);
        }

        // Any other answer that is not JSON (a stripped POST's file, text or empty answer) goes on as it is.
        if (!isJson)
        {
            return true;
        }

        var body = await proxyResponse.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        JsonNode? answer = null;
        var unreadable = false;
        try
        {
            // A UTF-8 byte order mark is legal in an answer and the parser does not skip it.
            answer = JsonNode.Parse(SkipBom(body));
        }
        catch (JsonException)
        {
            unreadable = body.Length > 0;
        }

        if (unreadable && success && kind != BffRouteKind.Plain)
        {
            return await RefuseAsync(httpContext, proxyResponse, encoded, cancellationToken).ConfigureAwait(false);
        }

        if (answer is JsonObject tokens)
        {
            var element = JsonSerializer.SerializeToElement(tokens);
            BffSession? next = !success ? null : kind switch
            {
                BffRouteKind.ImpersonationStart => WithImpersonation(element),
                BffRouteKind.Token => BffTokenService.FromTokenAnswer(element),
                _ => null,
            };
            if (next is not null)
            {
                // A new id for every sign-in, switch or impersonation: a session id known before is worth nothing after.
                var sessionId = BffSessionStore.NewId();
                await store.SetAsync(sessionId, next, cancellationToken).ConfigureAwait(false);
                if (previousSessionId is not null)
                {
                    await store.RemoveAsync(previousSessionId, cancellationToken).ConfigureAwait(false);
                }

                httpContext.Response.Cookies.Append(options.CookieName, sessionId,
                    BffDefaults.SessionCookie(new DateTimeOffset(next.RefreshTokenExpiresAtUtc, TimeSpan.Zero)));
                if (httpContext.Request.Cookies.ContainsKey(BffSso.ChoiceCookieName(options)))
                {
                    httpContext.Response.Cookies.Delete(BffSso.ChoiceCookieName(options), BffDefaults.SessionCookie(null));
                }
            }

            // A start never lets a token through, even one the BFF could not keep: the browser holds the cookie only.
            if (next is not null || kind == BffRouteKind.ImpersonationStart || !success || TokenFields.Any(tokens.ContainsKey))
            {
                foreach (var field in TokenFields)
                {
                    tokens.Remove(field);
                }

                body = JsonSerializer.SerializeToUtf8Bytes(tokens);
            }
        }

        httpContext.Response.Headers.Remove("Transfer-Encoding");
        httpContext.Response.ContentLength = body.Length;
        httpContext.Response.ContentType ??= MediaTypeNames.Application.Json;
        await httpContext.Response.Body.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        return false;
    }

    private static ReadOnlySpan<byte> SkipBom(byte[] body) =>
        body.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? body.AsSpan(3) : body;

    private static async Task<bool> HasBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false)).Length > 0;

    /// <summary>Answers 502 in place of an answer the BFF cannot read: no cookie, no body of the API's, nothing logged of it.</summary>
    private async Task<bool> RefuseAsync(
        HttpContext httpContext, HttpResponseMessage proxyResponse, bool encoded, CancellationToken cancellationToken)
    {
        LogRefused(logger, kind.ToString(), httpContext.Request.Path.Value ?? string.Empty,
            encoded ? string.Join(',', proxyResponse.Content.Headers.ContentEncoding) : "none");
        httpContext.Response.Clear();
        httpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsync(
            "{\"title\":\"The answer could not be read.\",\"status\":502}", cancellationToken).ConfigureAwait(false);
        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "The BFF refused an API answer it cannot read (route kind {RouteKind}, path {Path}, content-encoding {ContentEncoding}); the browser gets 502")]
    private static partial void LogRefused(ILogger logger, string routeKind, string path, string contentEncoding);

    /// <summary>True when the BFF reads the answer of this request: a token route, or a POST of a browser session.</summary>
    private bool ReadsAnswer(string method) =>
        kind != BffRouteKind.Plain || (!passThrough && HttpMethods.IsPost(method));

    /// <summary>
    /// The user's session with the impersonation of a start's answer (an access token and no refresh token) added,
    /// or null when there is no session to add it to, or the user is already impersonating.
    /// </summary>
    private BffSession? WithImpersonation(JsonElement answer)
    {
        if (session is null || session.Impersonation is not null || session.IsImpersonationOnly
            || answer.ValueKind != JsonValueKind.Object
            || !answer.TryGetProperty("accessToken", out var access) || access.ValueKind != JsonValueKind.String
            || !answer.TryGetProperty("accessTokenExpiresAt", out var expires) || !expires.TryGetDateTime(out var expiresAt))
        {
            return null;
        }

        var utc = expiresAt.Kind == DateTimeKind.Local ? expiresAt.ToUniversalTime() : DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc);
        return session with { Impersonation = new BffImpersonation(access.GetString()!, utc) };
    }
}
