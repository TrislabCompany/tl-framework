using System.Buffers.Text;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Trislab.Framework.Bff;

/// <summary>A one-time code that hands an impersonation to another app, and when it stops working.</summary>
public sealed record BffHandoff(string Code, DateTime ExpiresAtUtc);

/// <summary>
/// The BFF's own calls to the API: it refreshes a session's tokens before they expire and revokes the session at
/// sign-out. Refreshes of one session run one at a time: the API rotates the refresh token and treats a reused one
/// as theft, so two parallel refreshes would end the session.
/// </summary>
public sealed partial class BffTokenService(
    BffApiChannel channel,
    BffSessionStore store,
    IOptions<BffOptions> options,
    TimeProvider timeProvider,
    ILogger<BffTokenService> logger)
{
    private static readonly SemaphoreSlim[] Locks = [.. Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1))];

    /// <summary>
    /// The session with an access token that is still good, refreshed when it is about to expire; null when the
    /// session is gone or can't be refreshed any more (the session is then removed).
    /// </summary>
    public async Task<BffSession?> GetFreshAsync(string sessionId, CancellationToken ct)
    {
        var session = await store.GetAsync(sessionId, ct).ConfigureAwait(false);
        if (session is not null)
        {
            session = await DropOverImpersonationAsync(sessionId, session, ct).ConfigureAwait(false);
        }

        // A session that holds only an impersonation has nothing to refresh: it ends with the impersonation.
        if (session is null || session.IsImpersonationOnly || !IsDue(session))
        {
            return session;
        }

        var gate = Locks[(int)((uint)StringComparer.Ordinal.GetHashCode(sessionId) % (uint)Locks.Length)];
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Another request may have refreshed it while this one waited.
            session = await store.GetAsync(sessionId, ct).ConfigureAwait(false);
            if (session is null || session.IsImpersonationOnly || !IsDue(session))
            {
                return session;
            }

            var (refreshed, refused) = await RefreshAsync(session, ct).ConfigureAwait(false);
            if (refused)
            {
                await store.RemoveAsync(sessionId, ct).ConfigureAwait(false);
                return null;
            }

            // Not reached: the old tokens go on, and the API answers for itself once they expire.
            if (refreshed is null)
            {
                return session;
            }

            // The user's own tokens rotate; a running impersonation goes on with its own token.
            refreshed = refreshed with { Impersonation = session.Impersonation };
            await store.SetAsync(sessionId, refreshed, ct).ConfigureAwait(false);
            return refreshed;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Revokes the session in the API (its refresh token dies with it); a failure is logged, never thrown.</summary>
    public async Task RevokeAsync(BffSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        var sessionClaim = ReadClaim(session.AccessToken, "sess");
        if (sessionClaim is null)
        {
            return;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete,
                string.Format(CultureInfo.InvariantCulture, options.Value.RevokeSessionRoute, Uri.EscapeDataString(sessionClaim)));
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.AccessToken);
            AddApp(request);
            using var response = await channel.Client.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogRevokeRefused(logger, (int)response.StatusCode);
            }
        }
        catch (HttpRequestException ex)
        {
            LogRevokeFailed(logger, ex);
        }
    }

    /// <summary>
    /// Sends a provider's ID token to the API's link route with the session's own access token, and the browser's
    /// address and user agent for the API's audit. Null when linked, else the API's error code.
    /// </summary>
    /// <summary>
    /// Ends a running impersonation in the API (the grant ends and the end is audited), so its token is worth
    /// nothing. True when it is over: ended now, or already ended, expired or revoked. False when the API could not be
    /// reached or failed, so the caller keeps the impersonation and can try again.
    /// </summary>
    public async Task<bool> EndImpersonationAsync(BffSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Impersonation is not { } impersonation)
        {
            return true;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Impersonation.EndRoute);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", impersonation.AccessToken);
            AddApp(request);
            using var response = await channel.Client.SendAsync(request, ct).ConfigureAwait(false);
            // Only an answer that says it is over (not signed in, forbidden, not found, conflict) ends it here; a
            // server error, a timeout or a rate limit keeps it, so the end is neither lost nor left unaudited.
            if ((int)response.StatusCode >= 500 || response.StatusCode is System.Net.HttpStatusCode.RequestTimeout or System.Net.HttpStatusCode.TooManyRequests)
            {
                LogEndFailedStatus(logger, (int)response.StatusCode);
                return false;
            }

            if (!response.IsSuccessStatusCode)
            {
                // The impersonation is over already (ended, expired or revoked): nothing is left to end.
                LogEndRefused(logger, (int)response.StatusCode);
                return true;
            }

            // The API answers the user's own tokens, with a new session. The BFF still has the original, so the new
            // one is revoked at once rather than left alive for nobody.
            using var answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct)
                .ConfigureAwait(false);
            if (FromTokenAnswer(answer.RootElement) is { } issued)
            {
                await RevokeAsync(issued, ct).ConfigureAwait(false);
            }

            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogEndFailed(logger, ex);
            return false;
        }
    }

    /// <summary>
    /// Asks the API for a one-time code that hands the session's impersonation to <paramref name="app"/>; null when
    /// the API refused or could not be reached.
    /// </summary>
    public async Task<BffHandoff?> IssueHandoffAsync(BffSession session, string app, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Impersonation is not { } impersonation)
        {
            return null;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Impersonation.HandoffRoute)
            {
                Content = JsonContent.Create(new { app }),
            };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", impersonation.AccessToken);
            AddApp(request);
            using var response = await channel.Client.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogHandoffRefused(logger, (int)response.StatusCode);
                return null;
            }

            using var answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct)
                .ConfigureAwait(false);
            var root = answer.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String
                && root.TryGetProperty("expiresAt", out var expires) && expires.TryGetDateTime(out var expiresAt)
                    ? new BffHandoff(code.GetString()!, ToUtc(expiresAt))
                    : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogHandoffFailed(logger, ex);
            return null;
        }
    }

    /// <summary>
    /// Exchanges a handoff code for a session that holds the impersonation, server to server: the token comes back to
    /// the BFF and never to the browser. Null for any refusal (used, expired, another app, ended) or failure.
    /// </summary>
    public async Task<BffSession?> RedeemHandoffAsync(string code, HttpContext browser, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(browser);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Impersonation.RedeemRoute)
            {
                Content = JsonContent.Create(new { code }),
            };
            AddApp(request);
            if (browser.Connection.RemoteIpAddress is { } ip)
            {
                request.Headers.TryAddWithoutValidation("X-Forwarded-For", ip.ToString());
            }

            request.Headers.TryAddWithoutValidation("User-Agent", browser.Request.Headers.UserAgent.ToString());
            using var response = await channel.Client.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogRedeemRefused(logger, (int)response.StatusCode);
                return null;
            }

            using var answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct)
                .ConfigureAwait(false);
            var root = answer.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("accessToken", out var token) && token.ValueKind == JsonValueKind.String
                && root.TryGetProperty("accessTokenExpiresAt", out var expires) && expires.TryGetDateTime(out var expiresAt)
                    ? BffSession.OfImpersonation(new BffImpersonation(token.GetString()!, ToUtc(expiresAt)))
                    : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogRedeemFailed(logger, ex);
            return null;
        }
    }

    /// <summary>An impersonation that ran out: the user's own session is back, or, for a session that held only it, gone.</summary>
    private async Task<BffSession?> DropOverImpersonationAsync(string sessionId, BffSession session, CancellationToken ct)
    {
        if (session.Impersonation is not { } impersonation
            || impersonation.ExpiresAtUtc > timeProvider.GetUtcNow().UtcDateTime)
        {
            return session;
        }

        if (session.IsImpersonationOnly)
        {
            await store.RemoveAsync(sessionId, ct).ConfigureAwait(false);
            return null;
        }

        var restored = session with { Impersonation = null };
        await store.SetAsync(sessionId, restored, ct).ConfigureAwait(false);
        return restored;
    }

    public async Task<string?> LinkSsoAsync(BffSession session, string provider, string idToken, HttpContext browser, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(browser);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.SsoLinkRoute)
            {
                Content = JsonContent.Create(new { provider, idToken }),
            };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.Bearer);
            AddApp(request);
            if (browser.Connection.RemoteIpAddress is { } ip)
            {
                request.Headers.TryAddWithoutValidation("X-Forwarded-For", ip.ToString());
            }

            request.Headers.TryAddWithoutValidation("User-Agent", browser.Request.Headers.UserAgent.ToString());
            using var response = await channel.Client.SendAsync(request, ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return null;
            }

            var code = BffSso.FailedCode;
            if (response.Content.Headers.ContentLength != 0)
            {
                using var answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct)
                    .ConfigureAwait(false);
                var root = answer.RootElement;
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
                {
                    code = c.GetString()!;
                }
            }

            LogSsoRefused(logger, (int)response.StatusCode, code);
            return code;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogSsoFailed(logger, ex);
            return BffSso.FailedCode;
        }
    }

    /// <summary>
    /// Sends a provider's ID token to the API's SSO sign-in, with the authenticator code when the account asked for it,
    /// the BFF's app, the tenant the browser asked for or the invitation the sign-in accepts, and the browser's address
    /// and user agent for the API's rate limit and audit.
    /// </summary>
    public async Task<BffSsoAnswer> ExchangeSsoAsync(
        string provider,
        string idToken,
        string? tenant,
        string? twoFactorCode,
        string? invitation,
        HttpContext browser,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(browser);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.SsoRoute)
            {
                Content = JsonContent.Create(new { provider, idToken, twoFactorCode, invitation }),
            };
            AddApp(request);
            if (!string.IsNullOrWhiteSpace(tenant))
            {
                request.Headers.TryAddWithoutValidation("tenant", tenant);
            }

            if (browser.Connection.RemoteIpAddress is { } ip)
            {
                request.Headers.TryAddWithoutValidation("X-Forwarded-For", ip.ToString());
            }

            request.Headers.TryAddWithoutValidation("User-Agent", browser.Request.Headers.UserAgent.ToString());
            using var response = await channel.Client.SendAsync(request, ct).ConfigureAwait(false);
            using var answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct)
                .ConfigureAwait(false);
            var root = answer.RootElement;
            if (!response.IsSuccessStatusCode)
            {
                var code = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String
                    ? c.GetString()!
                    : BffSso.FailedCode;
                LogSsoRefused(logger, (int)response.StatusCode, code);
                return new BffSsoAnswer(null, null, code, (int)response.StatusCode);
            }

            if (FromTokenAnswer(root) is { } session)
            {
                return new BffSsoAnswer(session, null, null);
            }

            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("tenantSelectionRequired", out var choose) && choose.ValueKind == JsonValueKind.True
                    ? new BffSsoAnswer(null, root.Clone(), null)
                    : new BffSsoAnswer(null, null, BffSso.FailedCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogSsoFailed(logger, ex);
            return new BffSsoAnswer(null, null, BffSso.FailedCode);
        }
    }

    /// <summary>A session from a token answer of the API, or null when the answer carries no tokens.</summary>
    public static BffSession? FromTokenAnswer(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object
            || !answer.TryGetProperty("accessToken", out var access) || access.ValueKind != JsonValueKind.String
            || !answer.TryGetProperty("refreshToken", out var refresh) || refresh.ValueKind != JsonValueKind.String
            || !answer.TryGetProperty("refreshTokenExpiresAt", out var refreshExpires) || !refreshExpires.TryGetDateTime(out var refreshExpiresAt))
        {
            return null;
        }

        var accessToken = access.GetString()!;
        var accessExpiresAt = answer.TryGetProperty("accessTokenExpiresAt", out var accessExpires) && accessExpires.TryGetDateTime(out var at)
            ? at
            : ExpiresAt(accessToken) ?? DateTime.MinValue;
        return new BffSession(accessToken, refresh.GetString()!, ToUtc(accessExpiresAt), ToUtc(refreshExpiresAt));
    }

    /// <summary>A claim of a JWT's payload, read without validation: the BFF only reads its own session's token.</summary>
    public static string? ReadClaim(string jwt, string claim)
    {
        ArgumentNullException.ThrowIfNull(jwt);
        var parts = jwt.Split('.');
        if (parts.Length != 3)
        {
            return null;
        }

        try
        {
            using var payload = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1]));
            if (!payload.RootElement.TryGetProperty(claim, out var value))
            {
                return null;
            }

            return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }

    private bool IsDue(BffSession session) =>
        session.AccessTokenExpiresAtUtc - options.Value.RefreshBeforeExpiry <= timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>The refreshed session; or refused (the API said no: the session is over); or neither (not reached).</summary>
    private async Task<(BffSession? Refreshed, bool Refused)> RefreshAsync(BffSession session, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.RefreshRoute)
            {
                Content = JsonContent.Create(new { refreshToken = session.RefreshToken }),
            };
            AddApp(request);
            using var response = await channel.Client.SendAsync(request, ct).ConfigureAwait(false);
            if ((int)response.StatusCode >= 500)
            {
                LogRefreshFailedStatus(logger, (int)response.StatusCode);
                return (null, false);
            }

            if (!response.IsSuccessStatusCode)
            {
                LogRefreshRefused(logger, (int)response.StatusCode);
                return (null, true);
            }

            using var answer = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct)
                .ConfigureAwait(false);
            var root = answer.RootElement;
            if (!root.TryGetProperty("token", out var token) || token.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("refreshToken", out var refresh) || refresh.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("refreshTokenExpiryTime", out var expires) || !expires.TryGetDateTime(out var refreshExpiresAt))
            {
                return (null, true);
            }

            var accessToken = token.GetString()!;
            return (new BffSession(accessToken, refresh.GetString()!, ExpiresAt(accessToken) ?? DateTime.MinValue, ToUtc(refreshExpiresAt)), false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogRefreshFailed(logger, ex);
            return (null, false);
        }
    }

    private void AddApp(HttpRequestMessage request)
    {
        if (!string.IsNullOrWhiteSpace(options.Value.App))
        {
            request.Headers.Add(BffDefaults.AppHeader, options.Value.App);
        }
    }

    private static DateTime? ExpiresAt(string jwt) =>
        long.TryParse(ReadClaim(jwt, "exp"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var exp)
            ? DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime
            : null;

    private static DateTime ToUtc(DateTime value) =>
        value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    [LoggerMessage(Level = LogLevel.Information, Message = "The API refused to refresh a BFF session ({StatusCode}); the session ends")]
    private static partial void LogRefreshRefused(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refreshing a BFF session failed; the old tokens go on")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refreshing a BFF session failed in the API ({StatusCode}); the old tokens go on")]
    private static partial void LogRefreshFailedStatus(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "The API refused to revoke a BFF session at sign-out ({StatusCode})")]
    private static partial void LogRevokeRefused(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ending an impersonation failed in the API ({StatusCode}); it stays")]
    private static partial void LogEndFailedStatus(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "The API refused to end an impersonation ({StatusCode}); it is over already")]
    private static partial void LogEndRefused(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ending an impersonation failed; it stays")]
    private static partial void LogEndFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The API refused an impersonation handoff ({StatusCode})")]
    private static partial void LogHandoffRefused(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An impersonation handoff could not reach the API")]
    private static partial void LogHandoffFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The API refused an impersonation handoff code ({StatusCode})")]
    private static partial void LogRedeemRefused(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Redeeming an impersonation handoff code could not reach the API")]
    private static partial void LogRedeemFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The API refused an SSO sign-in ({StatusCode}, {Code})")]
    private static partial void LogSsoRefused(ILogger logger, int statusCode, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An SSO sign-in could not reach the API")]
    private static partial void LogSsoFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Revoking a BFF session at sign-out failed")]
    private static partial void LogRevokeFailed(ILogger logger, Exception exception);
}
