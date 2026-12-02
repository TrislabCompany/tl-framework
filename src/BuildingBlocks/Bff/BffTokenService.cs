using System.Buffers.Text;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Trislab.Framework.Bff;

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
        if (session is null || !IsDue(session))
        {
            return session;
        }

        var gate = Locks[(int)((uint)StringComparer.Ordinal.GetHashCode(sessionId) % (uint)Locks.Length)];
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Another request may have refreshed it while this one waited.
            session = await store.GetAsync(sessionId, ct).ConfigureAwait(false);
            if (session is null || !IsDue(session))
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
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.AccessToken);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "The API refused an SSO sign-in ({StatusCode}, {Code})")]
    private static partial void LogSsoRefused(ILogger logger, int statusCode, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An SSO sign-in could not reach the API")]
    private static partial void LogSsoFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Revoking a BFF session at sign-out failed")]
    private static partial void LogRevokeFailed(ILogger logger, Exception exception);
}
