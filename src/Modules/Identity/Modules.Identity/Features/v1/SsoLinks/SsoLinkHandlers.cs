using System.Net;
using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Contracts.v1.SsoLinks;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Features.v1.SignInPolicy;
using Trislab.Modules.Identity.Localization;
using Trislab.Modules.Identity.Services;
using Trislab.Modules.Identity.Services.Sso;
using Mediator;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Trislab.Modules.Identity.Features.v1.SsoLinks;

/// <summary>The current user's linked providers, and which of them a tenant of theirs requires.</summary>
public sealed class GetMySsoLinksQueryHandler(
    ICurrentUser currentUser,
    SsoAccountLinks links,
    SsoLinkRules rules,
    IOptions<SsoOptions> sso) : IQueryHandler<GetMySsoLinksQuery, SsoLinksDto>
{
    public async ValueTask<SsoLinksDto> Handle(GetMySsoLinksQuery query, CancellationToken cancellationToken)
    {
        var userId = currentUser.GetUserId().ToString();
        var linked = await links.LinkedProvidersAsync(userId, cancellationToken).ConfigureAwait(false);
        var required = await rules.RequiredByTenantsAsync(userId, cancellationToken).ConfigureAwait(false);
        return new SsoLinksDto(
            linked.Select(p => new SsoLinkDto(p, required.Contains(p))).ToList(),
            SignInPolicyRules.Providers(sso.Value));
    }
}

/// <summary>
/// Links a provider to the signed-in user's account. The BFF ran the code flow and sends the provider's ID token with the
/// user's own access token. The token must be valid, fresh and unused, its subject not another account's, and the
/// provider must have verified the account's own e-mail address: a stolen session can't add someone else's provider
/// account as a way back in. Lifts a block the user's removal left, and is audited as <c>SignInLinked</c>.
/// </summary>
public sealed class LinkSsoCommandHandler(
    ICurrentUser currentUser,
    SsoTokenValidator validator,
    SsoAccountLinks links,
    IdentityDbContext db,
    UserManager<TrislabUser> userManager,
    IdentityAuditor auditor,
    IRequestContext requestContext,
    ISecurityAudit securityAudit) : ICommandHandler<LinkSsoCommand>
{
    public async ValueTask<Unit> Handle(LinkSsoCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var userId = currentUser.GetUserId().ToString();
        var provider = command.Provider.Trim().ToLowerInvariant();

        var identity = await validator.ValidateAsync(provider, command.IdToken, cancellationToken).ConfigureAwait(false);
        if (identity is null)
        {
            await FailAsync(userId, "SsoInvalidToken", cancellationToken).ConfigureAwait(false);
            throw new UnauthorizedException("single sign-on failed").Localized<IdentityResources>("Identity.SsoFailed");
        }

        var account = await db.FindAccountAsync(userId, cancellationToken).ConfigureAwait(false)
            ?? throw new UnauthorizedException();
        var holder = await links.FindLinkedAccountAsync(provider, identity.Subject, cancellationToken).ConfigureAwait(false);
        if (holder is not null && !string.Equals(holder.Id, account.Id, StringComparison.Ordinal))
        {
            await FailAsync(userId, "SsoLinkedToAnotherAccount", cancellationToken).ConfigureAwait(false);
            throw new CustomException("this sign-in is linked to another account", errors: null, HttpStatusCode.Conflict)
                .Localized<IdentityResources>("Identity.SsoLinkedToAnotherAccount");
        }

        if (account.IsServiceAccount
            || !identity.EmailVerified
            || string.IsNullOrWhiteSpace(identity.Email)
            || !string.Equals(userManager.NormalizeEmail(identity.Email.Trim()), account.NormalizedEmail, StringComparison.Ordinal))
        {
            await FailAsync(userId, "SsoLinkEmailMismatch", cancellationToken).ConfigureAwait(false);
            throw new ForbiddenException("the provider did not verify this account's e-mail address")
                .Localized<IdentityResources>("Identity.SsoLinkEmailMismatch");
        }

        if (!await links.ConsumeAsync(identity, cancellationToken).ConfigureAwait(false))
        {
            await FailAsync(userId, "SsoTokenReused", cancellationToken).ConfigureAwait(false);
            throw new UnauthorizedException("single sign-on failed").Localized<IdentityResources>("Identity.SsoFailed");
        }

        if (holder is null && !await links.TryLinkAsync(provider, identity.Subject, account.Id, cancellationToken).ConfigureAwait(false))
        {
            // A parallel sign-in linked the subject to another account first.
            throw new CustomException("this sign-in is linked to another account", errors: null, HttpStatusCode.Conflict)
                .Localized<IdentityResources>("Identity.SsoLinkedToAnotherAccount");
        }

        if (holder is null)
        {
            await auditor.WriteForAccountAsync(
                SecurityAction.SignInLinked,
                account.Id,
                nameof(SecurityAction.SignInLinked),
                new Dictionary<string, object?> { ["provider"] = provider, ["by"] = "owner", ["ip"] = requestContext.IpAddress },
                ct: cancellationToken).ConfigureAwait(false);
        }

        return Unit.Value;
    }

    private ValueTask FailAsync(string userId, string reason, CancellationToken ct) =>
        securityAudit.LoginFailedAsync(userId, requestContext.ClientId, reason, requestContext.IpAddress ?? "unknown", ct);
}

/// <summary>
/// Removes a provider from the signed-in user's account: its links go, a sign-in with it no longer links the account by
/// e-mail (<see cref="SsoLinkBlock"/>), and every session it signed in ends, in every tenant. A provider that a tenant
/// of the user requires stays: without it the user could not open that tenant. Audited as <c>SignInUnlinked</c>.
/// </summary>
public sealed class RemoveSsoLinkCommandHandler(
    ICurrentUser currentUser,
    SsoAccountLinks links,
    SsoLinkRules rules,
    IdentityDbContext db,
    IdentityAuditor auditor,
    IRequestContext requestContext,
    TimeProvider timeProvider) : ICommandHandler<RemoveSsoLinkCommand, bool>
{
    public async ValueTask<bool> Handle(RemoveSsoLinkCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var userId = currentUser.GetUserId().ToString();
        var provider = command.Provider.Trim().ToLowerInvariant();

        if ((await rules.RequiredByTenantsAsync(userId, cancellationToken).ConfigureAwait(false)).Contains(provider))
        {
            throw new CustomException("a tenant of yours requires this sign-in", errors: [provider], HttpStatusCode.Conflict)
                .Localized<IdentityResources>("Identity.SsoLinkRequiredByTenant");
        }

        if (!await links.UnlinkAsync(userId, provider, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var method = SignInMethods.Sso(provider);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var revoked = await SessionRevocation
            .RevokeSignedInByAsync(db, userId, method, userId, "SsoUnlinked", now, cancellationToken)
            .ConfigureAwait(false);

        await auditor.WriteForAccountAsync(
            SecurityAction.SignInUnlinked,
            userId,
            nameof(SecurityAction.SignInUnlinked),
            new Dictionary<string, object?> { ["provider"] = provider, ["revokedSessions"] = revoked, ["ip"] = requestContext.IpAddress },
            AuditSeverity.Warning,
            ct: cancellationToken).ConfigureAwait(false);
        return true;
    }
}

/// <summary>What limits the user's own linked sign-ins.</summary>
public sealed class SsoLinkRules(IdentityDbContext db, TenantSignInPolicyService policies)
{
    /// <summary>The providers that a tenant the user is an active, accepted member of requires.</summary>
    public async Task<HashSet<string>> RequiredByTenantsAsync(string userId, CancellationToken ct)
    {
        var tenantIds = await MembershipRules.ActiveTenantIdsAsync(db, userId, ct).ConfigureAwait(false);
        var required = await policies.GetRequiredProvidersAsync(tenantIds, ct).ConfigureAwait(false);
        return required.Values.ToHashSet(StringComparer.Ordinal);
    }
}
