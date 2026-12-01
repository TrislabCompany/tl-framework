using System.Net.Mime;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Yarp.ReverseProxy.Forwarder;

namespace Trislab.Framework.Bff;

/// <summary>
/// Shapes one forwarded request: the session's access token as the bearer, the BFF's own app, no browser cookie;
/// and on a token route, keeps the answer's tokens in a new session and sends the browser the rest.
/// </summary>
internal sealed class BffTransformer(
    BffOptions options,
    BffSessionStore store,
    string? accessToken,
    bool passThrough,
    bool isTokenRoute,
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

        // A caller with its own bearer (a script, a machine) keeps it; a browser gets its session's.
        if (!passThrough)
        {
            proxyRequest.Headers.Authorization = accessToken is null
                ? null
                : new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        }
    }

    public override async ValueTask<bool> TransformResponseAsync(
        HttpContext httpContext, HttpResponseMessage? proxyResponse, CancellationToken cancellationToken)
    {
        await base.TransformResponseAsync(httpContext, proxyResponse, cancellationToken).ConfigureAwait(false);

        if (!isTokenRoute || proxyResponse is null || !proxyResponse.IsSuccessStatusCode
            || proxyResponse.Content.Headers.ContentType?.MediaType is not { } mediaType
            || !mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var body = await proxyResponse.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        JsonNode? answer;
        try
        {
            answer = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            answer = null;
        }

        if (answer is JsonObject tokens
            && BffTokenService.FromTokenAnswer(JsonSerializer.SerializeToElement(tokens)) is { } session)
        {
            // A new id for every sign-in, switch or impersonation: a session id known before is worth nothing after.
            var sessionId = BffSessionStore.NewId();
            await store.SetAsync(sessionId, session, cancellationToken).ConfigureAwait(false);
            if (previousSessionId is not null)
            {
                await store.RemoveAsync(previousSessionId, cancellationToken).ConfigureAwait(false);
            }

            httpContext.Response.Cookies.Append(options.CookieName, sessionId,
                BffDefaults.SessionCookie(new DateTimeOffset(session.RefreshTokenExpiresAtUtc, TimeSpan.Zero)));
            if (httpContext.Request.Cookies.ContainsKey(BffSso.ChoiceCookieName(options)))
            {
                httpContext.Response.Cookies.Delete(BffSso.ChoiceCookieName(options), BffDefaults.SessionCookie(null));
            }

            foreach (var field in TokenFields)
            {
                tokens.Remove(field);
            }

            body = JsonSerializer.SerializeToUtf8Bytes(tokens);
        }

        httpContext.Response.Headers.Remove("Transfer-Encoding");
        httpContext.Response.ContentLength = body.Length;
        httpContext.Response.ContentType ??= MediaTypeNames.Application.Json;
        await httpContext.Response.Body.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        return false;
    }
}
