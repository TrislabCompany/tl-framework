using System.Buffers.Text;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Revoking a BFF session at sign-out failed")]
    private static partial void LogRevokeFailed(ILogger logger, Exception exception);
}
