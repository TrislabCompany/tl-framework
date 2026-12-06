using System.Net.Mime;
using System.Text;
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
        // POST answer through to the browser; nothing becomes a session.
        var plain = kind == BffRouteKind.Plain;
        if ((plain && !ReadsAnswer(httpContext.Request.Method)) || proxyResponse is null)
        {
            return true;
        }

        var success = proxyResponse.IsSuccessStatusCode;
        var encoded = proxyResponse.Content.Headers.ContentEncoding.Any(e => !string.Equals(e, "identity", StringComparison.OrdinalIgnoreCase));
        var mediaType = proxyResponse.Content.Headers.ContentType?.MediaType;
        var isJson = mediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true;

        // Fail closed: an answer the BFF cannot read may hold tokens, so the browser gets an error, never the raw body.
        // An encoded answer is unreadable, on any status and any type.
        if (encoded)
        {
            return await RefuseAsync(httpContext, true, proxyResponse, cancellationToken).ConfigureAwait(false);
        }

        // A plain POST's binary answer (a file, an image) is not read: it streams through as it is.
        if (plain && mediaType is not null && !isJson && !mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var (body, rest) = await ReadCappedAsync(proxyResponse, cancellationToken).ConfigureAwait(false);
        if (rest is not null)
        {
            // Over the cap. A token answer is never that big; any other POST's answer goes on, unread, as it is.
            if (!plain)
            {
                return await RefuseAsync(httpContext, false, proxyResponse, cancellationToken).ConfigureAwait(false);
            }

            await using (rest.ConfigureAwait(false))
            {
                await httpContext.Response.Body.WriteAsync(body, cancellationToken).ConfigureAwait(false);
                await rest.CopyToAsync(httpContext.Response.Body, cancellationToken).ConfigureAwait(false);
            }

            return false;
        }

        if (body.Length == 0)
        {
            return await PassOnAsync(httpContext, body, false, cancellationToken).ConfigureAwait(false);
        }

        JsonNode? answer = null;
        if (isJson)
        {
            try
            {
                // A UTF-8 byte order mark is legal in an answer and the parser does not skip it.
                answer = JsonNode.Parse(SkipBom(body));
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                // Handled below: unreadable (an ArgumentException is a duplicate property name).
            }
        }

        if (answer is not JsonObject tokens)
        {
            // Not a JSON object: a token route or an impersonation start never answers anything else. Any other
            // answer goes on unless a token field is in it: as a property name of the parsed JSON, or, in an answer
            // that is not JSON, anywhere in its bytes.
            var named = answer is not null ? HasTokenProperty(answer) : ContainsTokenName(body, proxyResponse);
            return plain && !named
                ? await PassOnAsync(httpContext, body, false, cancellationToken).ConfigureAwait(false)
                : await RefuseAsync(httpContext, false, proxyResponse, cancellationToken).ConfigureAwait(false);
        }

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
        if (!success)
        {
            // A failed answer is for the browser to read (a validation error names a field "refreshToken" and holds
            // messages): the token-named properties, at any depth, are removed and the rest goes on.
            if (RemoveTokenProperties(tokens, deep: true))
            {
                body = JsonSerializer.SerializeToUtf8Bytes(tokens);
            }
        }
        else
        {
            var removed = RemoveTokenProperties(tokens, deep: false);
            if (removed)
            {
                body = JsonSerializer.SerializeToUtf8Bytes(tokens);
            }

            // A token field nested in a success answer (an object or array inside) is not the BFF's to keep or strip.
            if (HasTokenProperty(tokens))
            {
                return await RefuseAsync(httpContext, false, proxyResponse, cancellationToken).ConfigureAwait(false);
            }
        }

        return await PassOnAsync(httpContext, body, true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The most an answer the BFF reads is buffered: a token answer is never this big (1 MiB).</summary>
    internal const int MaxAnswerBytes = 1024 * 1024;

    /// <summary>
    /// The answer's bytes up to <see cref="MaxAnswerBytes"/>; <c>Remainder</c> is the unread remainder of a longer answer,
    /// else null.
    /// </summary>
    private static async Task<(byte[] Body, Stream? Remainder)> ReadCappedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var collected = new MemoryStream();
        var chunk = new byte[16 * 1024];
        while (collected.Length <= MaxAnswerBytes)
        {
            var n = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                return (collected.ToArray(), null);
            }

            await collected.WriteAsync(chunk.AsMemory(0, n), cancellationToken).ConfigureAwait(false);
        }

        return (collected.ToArray(), stream);
    }

    private static async Task<bool> PassOnAsync(HttpContext httpContext, byte[] body, bool json, CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.Remove("Transfer-Encoding");
        httpContext.Response.ContentLength = body.Length;
        if (json)
        {
            httpContext.Response.ContentType ??= MediaTypeNames.Application.Json;
        }

        await httpContext.Response.Body.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        return false;
    }

    private static bool IsTokenField(string name) => TokenFields.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when a property named like a token field is anywhere in the JSON (values never count).</summary>
    private static bool HasTokenProperty(JsonNode node) => node switch
    {
        JsonObject o => o.Any(p => IsTokenField(p.Key) || (p.Value is not null && HasTokenProperty(p.Value))),
        JsonArray a => a.Any(v => v is not null && HasTokenProperty(v)),
        _ => false,
    };

    /// <summary>Removes the properties named like a token field (only the top level, or at any depth); true when one was.</summary>
    private static bool RemoveTokenProperties(JsonNode node, bool deep)
    {
        var removed = false;
        if (node is JsonObject o)
        {
            foreach (var name in o.Select(p => p.Key).Where(IsTokenField).ToList())
            {
                o.Remove(name);
                removed = true;
            }

            if (deep)
            {
                foreach (var child in o.Select(p => p.Value).OfType<JsonNode>().ToList())
                {
                    removed |= RemoveTokenProperties(child, true);
                }
            }
        }
        else if (node is JsonArray a && deep)
        {
            foreach (var child in a.OfType<JsonNode>().ToList())
            {
                removed |= RemoveTokenProperties(child, true);
            }
        }

        return removed;
    }

    private static ReadOnlySpan<byte> SkipBom(byte[] body) =>
        body.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? body.AsSpan(3) : body;

    /// <summary>
    /// True when a token field name is in the bytes of an answer that is not parsed as JSON, ignoring case. The
    /// bytes are scanned as they are (UTF-8, ASCII); UTF-16 is scanned too (decoded once) when the answer has a
    /// UTF-16 byte order mark or charset, or a zero byte.
    /// </summary>
    private static bool ContainsTokenName(byte[] body, HttpResponseMessage response)
    {
        var bytes = body.AsSpan();
        foreach (var field in TokenFields)
        {
            var name = Encoding.ASCII.GetBytes(field);
            var first = name[0];
            var start = 0;
            while (start + name.Length <= bytes.Length)
            {
                var at = bytes[start..].IndexOfAny((byte)(first | 0x20), (byte)(first & ~0x20));
                if (at < 0)
                {
                    break;
                }

                start += at;
                if (start + name.Length <= bytes.Length && System.Text.Ascii.EqualsIgnoreCase(bytes.Slice(start, name.Length), name))
                {
                    return true;
                }

                start++;
            }
        }

        var charset = response.Content.Headers.ContentType?.CharSet ?? string.Empty;
        var utf16 = charset.Contains("utf-16", StringComparison.OrdinalIgnoreCase) || charset.Contains("unicode", StringComparison.OrdinalIgnoreCase)
            || bytes.IndexOf((byte)0) >= 0;
        if (!utf16)
        {
            return false;
        }

        foreach (var encoding in new[] { Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            var text = encoding.GetString(body);
            if (TokenFields.Any(f => text.Contains(f, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Answers 502 in place of an answer the BFF cannot read: no cookie, no body of the API's, nothing logged of it.</summary>
    private async Task<bool> RefuseAsync(
        HttpContext httpContext, bool encoded, HttpResponseMessage proxyResponse, CancellationToken cancellationToken)
    {
        LogRefused(logger, kind.ToString(), encoded ? string.Join(',', proxyResponse.Content.Headers.ContentEncoding) : "none");
        httpContext.Response.Clear();
        httpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsync(
            "{\"title\":\"The answer could not be read.\",\"status\":502}", cancellationToken).ConfigureAwait(false);
        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "The BFF refused an API answer it cannot read or that holds tokens (route kind {RouteKind}, content-encoding {ContentEncoding}); the browser gets 502")]
    private static partial void LogRefused(ILogger logger, string routeKind, string contentEncoding);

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
