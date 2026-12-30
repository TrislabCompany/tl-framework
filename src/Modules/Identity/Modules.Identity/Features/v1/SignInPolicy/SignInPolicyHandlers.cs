using System.Net;
using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Contracts.v1.SignInPolicy;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Localization;
using Trislab.Modules.Identity.Services;
using Trislab.Modules.Identity.Services.Sso;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Trislab.Modules.Identity.Features.v1.SignInPolicy;

/// <summary>Reads the current tenant's sign-in policy.</summary>
public sealed class GetSignInPolicyQueryHandler(
    ITenantAccessor tenant,
    TenantSignInPolicyService policies,
    IOptions<SsoOptions> sso) : IQueryHandler<GetSignInPolicyQuery, SignInPolicyDto>
{
    public async ValueTask<SignInPolicyDto> Handle(GetSignInPolicyQuery query, CancellationToken cancellationToken)
    {
        var tenantId = SignInPolicyRules.TenantOf(tenant);
        var required = await policies.GetRequiredProviderAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return new SignInPolicyDto(required, SignInPolicyRules.Providers(sso.Value));
    }
}

/// <summary>
/// Sets the current tenant's sign-in policy (ADR-015 of tl-product-ideas). Requiring a provider needs a session signed in
/// by it: an administrator never locks the tenant against themselves, and the provider is known to work. Then every
/// session of the tenant signed in otherwise is revoked, and ends at its next refresh. The change is audited.
/// </summary>
public sealed class SetSignInPolicyCommandHandler(
    ITenantAccessor tenant,
    ICurrentUser currentUser,
    IdentityDbContext db,
    IdentityAuditor auditor,
    IOptions<SsoOptions> sso,
    TimeProvider timeProvider) : ICommandHandler<SetSignInPolicyCommand, SignInPolicyDto>
{
    public async ValueTask<SignInPolicyDto> Handle(SetSignInPolicyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tenantId = SignInPolicyRules.TenantOf(tenant);
        var userId = currentUser.GetUserId().ToString();
        var providers = SignInPolicyRules.Providers(sso.Value);

        string? provider = null;
        if (!string.IsNullOrWhiteSpace(command.RequiredSsoProvider))
        {
            provider = command.RequiredSsoProvider.Trim().ToLowerInvariant();
            if (!providers.Contains(provider, StringComparer.Ordinal))
            {
                throw new CustomException("no single sign-on provider has this name", errors: null, HttpStatusCode.BadRequest)
                    .Localized<IdentityResources>("Identity.SsoProviderUnknown");
            }

            if (!string.Equals(await CallerSignInMethodAsync(cancellationToken).ConfigureAwait(false), SignInMethods.Sso(provider), StringComparison.Ordinal))
            {
                throw new CustomException("sign in with this provider first", errors: null, HttpStatusCode.Conflict)
                    .Localized<IdentityResources>("Identity.SsoPolicyNeedsSsoSession");
            }
        }

        var policy = await db.TenantSignInPolicies
            .FirstOrDefaultAsync(p => p.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (policy is null)
        {
            policy = TenantSignInPolicy.Create(tenantId);
            db.TenantSignInPolicies.Add(policy);
        }

        var before = policy.RequiredSsoProvider;
        var now = timeProvider.GetUtcNow().UtcDateTime;
        policy.Require(provider, userId, now);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var revoked = 0;
        if (provider is not null)
        {
            // The tenant's sessions only (the query filter): any other method stops opening it.
            var method = SignInMethods.Sso(provider);
            revoked = await db.UserSessions
                .Where(s => !s.IsRevoked && s.SignInMethod != method)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.IsRevoked, true)
                    .SetProperty(s => s.RevokedAt, now)
                    .SetProperty(s => s.RevokedBy, userId)
                    .SetProperty(s => s.RevokedReason, "SsoRequired"), cancellationToken)
                .ConfigureAwait(false);
        }

        await auditor.WriteAsync(
            SecurityAction.SignInPolicyChanged,
            userId,
            nameof(SecurityAction.SignInPolicyChanged),
            new Dictionary<string, object?> { ["from"] = before, ["to"] = provider, ["revokedSessions"] = revoked },
            AuditSeverity.Warning,
            cancellationToken).ConfigureAwait(false);

        return new SignInPolicyDto(provider, providers);
    }

    /// <summary>How the caller's own session signed in; null without a live session (an API key's token has none).</summary>
    private async Task<string?> CallerSignInMethodAsync(CancellationToken ct)
    {
        var claim = currentUser.GetUserClaims()?.FirstOrDefault(c => c.Type == IdentityService.SessionClaim)?.Value;
        if (!Guid.TryParse(claim, out var sessionId))
        {
            return null;
        }

        return await db.UserSessions.AsNoTracking()
            .Where(s => s.Id == sessionId && !s.IsRevoked)
            .Select(s => s.SignInMethod)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }
}

internal static class SignInPolicyRules
{
    public static string TenantOf(ITenantAccessor tenant) =>
        tenant.TenantInfo?.Id ?? throw new UnauthorizedException("missing tenant context").Localized("Error.InvalidTenant");

    public static List<string> Providers(SsoOptions options) =>
        options.Providers.Keys.Select(k => k.ToLowerInvariant()).Order(StringComparer.Ordinal).ToList();
}
