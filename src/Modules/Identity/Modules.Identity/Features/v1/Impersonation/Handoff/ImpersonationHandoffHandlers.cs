using System.Buffers.Text;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Contracts.v1.Impersonation;
using Trislab.Modules.Identity.Contracts.v1.Impersonation.Handoff;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Features.v1.Impersonation.StartImpersonation;
using Trislab.Modules.Identity.Features.v1.Tokens.TokenGeneration;
using Trislab.Modules.Identity.Localization;
using Trislab.Modules.Identity.Services;

namespace Trislab.Modules.Identity.Features.v1.Impersonation.Handoff;

/// <summary>What the two handoff handlers share: the apps, the code and its hash.</summary>
internal static class ImpersonationHandoffs
{
    /// <summary>A code is 256 random bits, URL-safe: 43 characters.</summary>
    public const int CodeLength = 43;

    public static string NewCode() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>The SHA-256 of the code, in hex: the only form the database ever sees.</summary>
    public static string Hash(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    /// <summary>The app a code names, normalized, or null when it is not one of the two apps.</summary>
    public static string? NormalizeApp(string? app)
    {
        if (string.Equals(app, GenerateTokenEndpoint.AppAdmin, StringComparison.OrdinalIgnoreCase))
        {
            return GenerateTokenEndpoint.AppAdmin;
        }

        return string.Equals(app, GenerateTokenEndpoint.AppDashboard, StringComparison.OrdinalIgnoreCase)
            ? GenerateTokenEndpoint.AppDashboard
            : null;
    }

    public static CustomException AppRequired() =>
        new CustomException("the app must be admin or dashboard", errors: null, System.Net.HttpStatusCode.BadRequest)
            .Localized<IdentityResources>("Identity.AppRequired");

    /// <summary>One answer for every refusal (unknown, used, expired, another app, grant over): nothing to probe.</summary>
    public static CustomException Invalid() =>
        new UnauthorizedException("the handoff code is invalid, used or expired")
            .Localized<IdentityResources>("Identity.ImpersonationHandoffInvalid");
}

public sealed partial class IssueImpersonationHandoffCommandHandler(
    IdentityDbContext db,
    ICurrentUser currentUser,
    IImpersonationGrantService grants,
    IdentityAuditor auditor,
    IOptions<TenancyOptions> tenancy,
    TimeProvider timeProvider,
    ILogger<IssueImpersonationHandoffCommandHandler> logger)
    : ICommandHandler<IssueImpersonationHandoffCommand, ImpersonationHandoffResponse>
{
    public async ValueTask<ImpersonationHandoffResponse> Handle(
        IssueImpersonationHandoffCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.IsAuthenticated())
        {
            throw new UnauthorizedException();
        }

        var claims = currentUser.GetUserClaims()?.ToList() ?? throw new UnauthorizedException();
        var actorUserId = claims.FirstOrDefault(c => c.Type == ClaimConstants.ActorSubject)?.Value;
        var actorTenantId = claims.FirstOrDefault(c => c.Type == ClaimConstants.ActorTenant)?.Value;
        var jti = claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.Jti)?.Value;
        if (string.IsNullOrWhiteSpace(actorUserId) || string.IsNullOrWhiteSpace(actorTenantId) || string.IsNullOrWhiteSpace(jti))
        {
            throw new CustomException("current session is not an impersonation session", errors: null, System.Net.HttpStatusCode.BadRequest)
                .Localized<IdentityResources>("Identity.NotAnImpersonationSession");
        }

        var app = ImpersonationHandoffs.NormalizeApp(request.App) ?? throw ImpersonationHandoffs.AppRequired();
        var targetTenantId = currentUser.GetTenant() ?? string.Empty;
        TenantSignInService.EnsureAppBoundary(app, targetTenantId, tenancy.Value.Mode == TenancyMode.Multitenant);

        // The token passed the grant check on its way in; checking again keeps a code from outliving an ended grant.
        if (await grants.IsRevokedOrEndedAsync(jti, cancellationToken).ConfigureAwait(false))
        {
            throw ImpersonationHandoffs.Invalid();
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        await db.ImpersonationHandoffs.Where(h => h.ExpiresAtUtc < now).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        var code = ImpersonationHandoffs.NewCode();
        var handoff = ImpersonationHandoff.Create(ImpersonationHandoffs.Hash(code), jti, app, now);
        db.ImpersonationHandoffs.Add(handoff);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await auditor.WriteForAccountAsync(
            SecurityAction.ImpersonationHandoffIssued,
            actorUserId,
            nameof(SecurityAction.ImpersonationHandoffIssued),
            new Dictionary<string, object?>
            {
                ["actorTenant"] = actorTenantId,
                ["targetUser"] = currentUser.GetUserId().ToString(),
                ["targetTenant"] = targetTenantId,
                ["app"] = app,
                ["grantJti"] = jti,
            },
            AuditSeverity.Warning,
            alsoTenantId: actorTenantId,
            ct: cancellationToken).ConfigureAwait(false);

        LogIssued(logger, actorUserId, app, jti);
        return new ImpersonationHandoffResponse(code, handoff.ExpiresAtUtc);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Impersonation handoff issued: actor {ActorUserId} for app {App} jti={Jti}")]
    private static partial void LogIssued(ILogger logger, string actorUserId, string app, string jti);
}

public sealed partial class RedeemImpersonationHandoffCommandHandler(
    IdentityDbContext db,
    IIdentityService identityService,
    ITokenService tokenService,
    IImpersonationGrantService grants,
    IdentityAuditor auditor,
    IOptions<TenancyOptions> tenancy,
    TimeProvider timeProvider,
    ILogger<RedeemImpersonationHandoffCommandHandler> logger)
    : ICommandHandler<RedeemImpersonationHandoffCommand, ImpersonationResponse>
{
    public async ValueTask<ImpersonationResponse> Handle(
        RedeemImpersonationHandoffCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var code = request.Code;
        if (string.IsNullOrEmpty(code) || code.Length != ImpersonationHandoffs.CodeLength)
        {
            throw ImpersonationHandoffs.Invalid();
        }

        var app = ImpersonationHandoffs.NormalizeApp(request.App) ?? throw ImpersonationHandoffs.AppRequired();
        var hash = ImpersonationHandoffs.Hash(code);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // One conditional update decides: of two redeems, one wins, and the other app, an expired code and a used
        // one all match nothing.
        var redeemed = await db.ImpersonationHandoffs
            .Where(h => h.Id == hash && h.UsedAtUtc == null && h.ExpiresAtUtc > now && h.App == app)
            .ExecuteUpdateAsync(u => u.SetProperty(h => h.UsedAtUtc, now), cancellationToken)
            .ConfigureAwait(false);
        if (redeemed == 0)
        {
            LogRefused(logger, app);
            throw ImpersonationHandoffs.Invalid();
        }

        var handoff = await db.ImpersonationHandoffs.AsNoTracking().SingleAsync(h => h.Id == hash, cancellationToken).ConfigureAwait(false);
        var grant = await db.ImpersonationGrants.AsNoTracking().FirstOrDefaultAsync(g => g.Jti == handoff.GrantJti, cancellationToken).ConfigureAwait(false);
        if (grant is null || grant.ExpiresAtUtc <= now || await grants.IsRevokedOrEndedAsync(grant.Jti, cancellationToken).ConfigureAwait(false))
        {
            LogRefused(logger, app);
            throw ImpersonationHandoffs.Invalid();
        }

        TenantSignInService.EnsureAppBoundary(app, grant.ImpersonatedTenantId, tenancy.Value.Mode == TenancyMode.Multitenant);

        var target = await identityService.BuildClaimsForUserAsync(grant.ImpersonatedUserId, grant.ImpersonatedTenantId, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            LogRefused(logger, app);
            throw ImpersonationHandoffs.Invalid();
        }

        // The grant's own jti and end: the new token lives no longer than the impersonation it belongs to, and
        // ending or revoking the grant ends it with every other token of it.
        var claims = StartImpersonationCommandHandler.ImpersonationClaims(target.Claims, grant.Jti, grant.ActorUserId, grant.ActorTenantId);
        var (accessToken, expiresAt) = await tokenService
            .IssueAccessOnlyAsync(target.Subject, claims, grant.ExpiresAtUtc - now, cancellationToken)
            .ConfigureAwait(false);

        await auditor.WriteForAccountAsync(
            SecurityAction.ImpersonationHandoffRedeemed,
            grant.ActorUserId,
            nameof(SecurityAction.ImpersonationHandoffRedeemed),
            new Dictionary<string, object?>
            {
                ["actorTenant"] = grant.ActorTenantId,
                ["targetUser"] = grant.ImpersonatedUserId,
                ["targetTenant"] = grant.ImpersonatedTenantId,
                ["app"] = app,
                ["grantJti"] = grant.Jti,
            },
            AuditSeverity.Warning,
            alsoTenantId: grant.ActorTenantId,
            ct: cancellationToken).ConfigureAwait(false);

        LogRedeemed(logger, grant.ActorUserId, app, grant.Jti);
        return new ImpersonationResponse(
            accessToken, expiresAt, grant.ActorUserId, grant.ActorTenantId, target.Subject, grant.ImpersonatedTenantId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "An impersonation handoff code was refused for app {App}")]
    private static partial void LogRefused(ILogger logger, string app);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Impersonation handoff redeemed: actor {ActorUserId} in app {App} jti={Jti}")]
    private static partial void LogRedeemed(ILogger logger, string actorUserId, string app, string jti);
}
