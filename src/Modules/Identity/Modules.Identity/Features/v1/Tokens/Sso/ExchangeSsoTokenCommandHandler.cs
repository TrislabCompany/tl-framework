using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.v1.Tokens.Sso;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Localization;
using Trislab.Modules.Identity.Services;
using Trislab.Modules.Identity.Services.Sso;
using Mediator;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Trislab.Modules.Identity.Features.v1.Tokens.Sso;

/// <summary>
/// Signs a user in with a provider's ID token (ADR-015 of tl-product-ideas), in this order:
/// <list type="number">
/// <item>The token must be valid and fresh (<see cref="SsoTokenValidator"/>).</item>
/// <item>The account is the one linked to the provider's subject, or at the first sign-in the one with the token's
/// verified e-mail address, unless the owner unlinked that provider (<see cref="SsoLinkBlock"/>). SSO never creates
/// an account: invitations stay the only way in.</item>
/// <item>An account with an authenticator app also gives its code, whatever the provider checked: the provider never
/// replaces the account's own second factor. A wrong code counts as a failed attempt.</item>
/// <item>Only then is the token used up (it works once) and a first sign-in linked, with an audit record.</item>
/// </list>
/// From there it is a sign-in like any other: the account, membership, tenant and app checks are the same, and a
/// tenant that requires another provider stays closed.
/// <para>With an invitation, the sign-in accepts it first: the provider's sign-in must be the invited account's, and
/// the invitation's tenant opens. That is how a new member of a tenant that requires single sign-on joins.</para>
/// </summary>
public sealed class ExchangeSsoTokenCommandHandler(
    SsoTokenValidator validator,
    SsoAccountLinks links,
    TwoFactorVerifier twoFactor,
    MembershipInvitationService invitations,
    TenantSignInPolicyService policies,
    UserManager<TrislabUser> userManager,
    IdentityDbContext db,
    TenantSignInService signIn,
    ISecurityAudit securityAudit,
    IdentityAuditor auditor,
    IRequestContext requestContext,
    AuditSubjectHasher subjectHasher)
    : ICommandHandler<ExchangeSsoTokenCommand, SignInResponse>
{
    public async ValueTask<SignInResponse> Handle(ExchangeSsoTokenCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var caller = new SignInCaller(
            requestContext.IpAddress ?? "unknown",
            requestContext.UserAgent ?? "unknown",
            requestContext.ClientId);

        var identity = await validator.ValidateAsync(request.Provider, request.IdToken, cancellationToken).ConfigureAwait(false);
        if (identity is null)
        {
            await FailAsync($"sso:{request.Provider}", "SsoInvalidToken", caller, cancellationToken).ConfigureAwait(false);
            throw Failed();
        }

        var method = SignInMethods.Sso(request.Provider);
        if (!string.IsNullOrWhiteSpace(request.Invitation))
        {
            return await AcceptInvitationAsync(request, identity, method, caller, cancellationToken).ConfigureAwait(false);
        }

        var linked = await links.FindLinkedAccountAsync(request.Provider, identity.Subject, cancellationToken).ConfigureAwait(false);
        var user = linked ?? await FindAccountToLinkAsync(request.Provider, identity, request.Tenant, caller, cancellationToken).ConfigureAwait(false);
        if (user.IsServiceAccount)
        {
            await FailAsync(user.Id, "SsoServiceAccount", caller, cancellationToken).ConfigureAwait(false);
            throw new UnauthorizedException();
        }

        await VerifyAndConsumeAsync(request, identity, user, caller, cancellationToken).ConfigureAwait(false);

        if (linked is null)
        {
            await LinkAsync(request.Provider, identity, user, caller, cancellationToken).ConfigureAwait(false);
        }

        return await signIn
            .SignInAsync(user.Id, request.Tenant, request.App, caller with { Email = user.Email }, method, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Accepts an invitation with the provider's sign-in, then opens its tenant. The sign-in must be the invited
    /// account's: its linked subject, or the address the provider verified, which also proves a new account's address.
    /// A tenant that requires another provider refuses before anything is used up.
    /// </summary>
    private async Task<SignInResponse> AcceptInvitationAsync(
        ExchangeSsoTokenCommand request, SsoIdentity identity, string method, SignInCaller caller, CancellationToken ct)
    {
        var target = await invitations.FindPendingAsync(request.Invitation!, ct).ConfigureAwait(false);
        var required = await policies.GetRequiredProviderAsync(target.TenantId, ct).ConfigureAwait(false);
        if (!TenantSignInPolicyService.Allows(required, method))
        {
            throw TenantSignInPolicyService.SsoRequired(required!);
        }

        var account = await db.FindAccountAsync(target.UserId, ct).ConfigureAwait(false) ?? throw Failed();
        var linked = await links.FindLinkedAccountAsync(request.Provider, identity.Subject, ct).ConfigureAwait(false);
        if (linked is null && (!identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Email)))
        {
            await FailAsync($"sso:{request.Provider}", "SsoEmailNotVerified", caller, ct).ConfigureAwait(false);
            throw new UnauthorizedException("the provider did not verify the e-mail address")
                .Localized<IdentityResources>("Identity.SsoEmailNotVerified");
        }

        var owner = linked is not null
            ? string.Equals(linked.Id, account.Id, StringComparison.Ordinal)
            : string.Equals(userManager.NormalizeEmail(identity.Email!.Trim()), account.NormalizedEmail, StringComparison.Ordinal);
        if (!owner || account.IsServiceAccount)
        {
            await FailAsync(account.Id, "SsoInvitationForAnotherAccount", caller, ct).ConfigureAwait(false);
            throw new ForbiddenException("this invitation is for another account")
                .Localized<IdentityResources>("Identity.InvitationForAnotherAccount");
        }

        if (linked is null && await links.IsBlockedAsync(account.Id, request.Provider, ct).ConfigureAwait(false))
        {
            throw await LinkRemovedAsync(account.Id, caller, ct).ConfigureAwait(false);
        }

        await VerifyAndConsumeAsync(request, identity, account, caller, ct).ConfigureAwait(false);
        await invitations.AcceptBySsoAsync(request.Invitation!, account.Id, ct).ConfigureAwait(false);
        if (linked is null)
        {
            await LinkAsync(request.Provider, identity, account, caller, ct).ConfigureAwait(false);
        }

        return await signIn
            .SignInAsync(account.Id, target.TenantId, request.App, caller with { Email = account.Email }, method, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The account's own second factor, then the token is used up. The code comes first: the BFF sends the same token
    /// again with the code the user then types.
    /// </summary>
    private async Task VerifyAndConsumeAsync(
        ExchangeSsoTokenCommand request, SsoIdentity identity, TrislabUser user, SignInCaller caller, CancellationToken ct)
    {
        if (user.TwoFactorEnabled)
        {
            await twoFactor.VerifyOrThrowAsync(user, request.TwoFactorCode).ConfigureAwait(false);
        }

        if (!await links.ConsumeAsync(identity, ct).ConfigureAwait(false))
        {
            await FailAsync($"sso:{request.Provider}", "SsoTokenReused", caller, ct).ConfigureAwait(false);
            throw Failed();
        }
    }

    /// <summary>
    /// The first sign-in with a provider: the account with the token's address, when the provider verified it and the
    /// account's owner confirmed it with us too. An unconfirmed account may have a password someone else set.
    /// </summary>
    private async Task<TrislabUser> FindAccountToLinkAsync(
        string provider, SsoIdentity identity, string? tenant, SignInCaller caller, CancellationToken ct)
    {
        if (!identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Email))
        {
            await FailAsync($"sso:{provider}", "SsoEmailNotVerified", caller, ct).ConfigureAwait(false);
            throw new UnauthorizedException("the provider did not verify the e-mail address")
                .Localized<IdentityResources>("Identity.SsoEmailNotVerified");
        }

        var user = await userManager.FindByEmailAsync(identity.Email.Trim().Normalize()).ConfigureAwait(false);
        if (user is null || user.IsServiceAccount || !user.EmailConfirmed)
        {
            await FailAsync(subjectHasher.Email(identity.Email), "SsoNoAccount", caller, ct).ConfigureAwait(false);
            throw new UnauthorizedException("no account uses this e-mail address")
                .Localized<IdentityResources>("Identity.SsoNoAccount");
        }

        if (await links.IsBlockedAsync(user.Id, provider, ct).ConfigureAwait(false)
            && !await IsRequiredByOwnTenantAsync(user.Id, provider, tenant, ct).ConfigureAwait(false))
        {
            throw await LinkRemovedAsync(user.Id, caller, ct).ConfigureAwait(false);
        }

        return user;
    }

    /// <summary>
    /// Whether the sign-in opens a tenant the account is already a member of, and that tenant requires the provider.
    /// Then the owner's block gives way: the provider is the member's only way into their tenant, and a block must not
    /// lock them out. Membership first, so a tenant someone else runs can't lift the block.
    /// </summary>
    private async Task<bool> IsRequiredByOwnTenantAsync(string userId, string provider, string? tenant, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(tenant)
            || !string.Equals(await policies.GetRequiredProviderAsync(tenant, ct).ConfigureAwait(false), provider, StringComparison.Ordinal))
        {
            return false;
        }

        return (await MembershipRules.ActiveTenantIdsAsync(db, userId, ct).ConfigureAwait(false)).Contains(tenant);
    }

    private async Task<CustomException> LinkRemovedAsync(string userId, SignInCaller caller, CancellationToken ct)
    {
        await FailAsync(userId, "SsoLinkRemoved", caller, ct).ConfigureAwait(false);
        return new UnauthorizedException("the account's owner removed this sign-in")
            .Localized<IdentityResources>("Identity.SsoLinkRemoved");
    }

    /// <summary>
    /// Links the provider's subject to the account (<see cref="SsoAccountLinks.TryLinkAsync"/>), and tells every tenant
    /// of the account.
    /// </summary>
    private async Task LinkAsync(string provider, SsoIdentity identity, TrislabUser user, SignInCaller caller, CancellationToken ct)
    {
        if (!await links.TryLinkAsync(provider, identity.Subject, user.Id, ct).ConfigureAwait(false))
        {
            // Another account holds this subject already (a race with a parallel first sign-in): refuse.
            await FailAsync(user.Id, "SsoLinkFailed", caller, ct).ConfigureAwait(false);
            throw Failed();
        }

        await auditor.WriteForAccountAsync(
            SecurityAction.SignInLinked,
            user.Id,
            nameof(SecurityAction.SignInLinked),
            new Dictionary<string, object?> { ["provider"] = provider, ["ip"] = caller.IpAddress },
            ct: ct).ConfigureAwait(false);
    }

    private static CustomException Failed() =>
        new UnauthorizedException("single sign-on failed").Localized<IdentityResources>("Identity.SsoFailed");

    private ValueTask FailAsync(string subject, string reason, SignInCaller caller, CancellationToken ct) =>
        securityAudit.LoginFailedAsync(subject, caller.ClientId, reason, caller.IpAddress, ct);
}
