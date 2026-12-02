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
/// Signs a user in with a provider's ID token (D-46 of tl-product-ideas), in this order:
/// <list type="number">
/// <item>The token must be valid and fresh (<see cref="SsoTokenValidator"/>).</item>
/// <item>The account is the one linked to the provider's subject, or at the first sign-in the one with the token's
/// verified e-mail address. SSO never creates an account: invitations stay the only way in.</item>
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
    TwoFactorVerifier twoFactor,
    MembershipInvitationService invitations,
    TenantSignInPolicyService policies,
    UserManager<TrislabUser> userManager,
    IdentityDbContext db,
    TenantSignInService signIn,
    ISecurityAudit securityAudit,
    IdentityAuditor auditor,
    IRequestContext requestContext,
    AuditSubjectHasher subjectHasher,
    TimeProvider timeProvider)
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

        var linked = await FindLinkedAccountAsync(request.Provider, identity.Subject, cancellationToken).ConfigureAwait(false);
        var user = linked ?? await FindAccountToLinkAsync(request.Provider, identity, caller, cancellationToken).ConfigureAwait(false);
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
        var linked = await FindLinkedAccountAsync(request.Provider, identity.Subject, ct).ConfigureAwait(false);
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

        if (!await ConsumeAsync(identity, ct).ConfigureAwait(false))
        {
            await FailAsync($"sso:{request.Provider}", "SsoTokenReused", caller, ct).ConfigureAwait(false);
            throw Failed();
        }
    }

    /// <summary>
    /// The account linked to the provider's subject. Not <c>UserManager.FindByLoginAsync</c>: it finds the account by
    /// id, which only sees members of the current tenant, and a sign-in may have no tenant yet.
    /// </summary>
    private async Task<TrislabUser?> FindLinkedAccountAsync(string provider, string subject, CancellationToken ct)
    {
        var userId = await db.UserLogins.AsNoTracking()
            .Where(l => l.LoginProvider == provider && l.ProviderKey == subject)
            .Select(l => l.UserId)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
        return userId is null ? null : await db.FindAccountAsync(userId, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The first sign-in with a provider: the account with the token's address, when the provider verified it and the
    /// account's owner confirmed it with us too. An unconfirmed account may have a password someone else set.
    /// </summary>
    private async Task<TrislabUser> FindAccountToLinkAsync(
        string provider, SsoIdentity identity, SignInCaller caller, CancellationToken ct)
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

        return user;
    }

    /// <summary>
    /// Links the provider's subject to the account, and tells every tenant of the account. Only the login row is
    /// written: <c>UserManager.AddLoginAsync</c> would also save the whole account as it was read, over any change
    /// made to it since.
    /// </summary>
    private async Task LinkAsync(string provider, SsoIdentity identity, TrislabUser user, SignInCaller caller, CancellationToken ct)
    {
        var login = new IdentityUserLogin<string>
        {
            LoginProvider = provider,
            ProviderKey = identity.Subject,
            ProviderDisplayName = provider,
            UserId = user.Id,
        };
        db.UserLogins.Add(login);
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Another account holds this subject already (a race with a parallel first sign-in): refuse.
            db.Entry(login).State = EntityState.Detached;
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

    /// <summary>Records the token as used until it expires; false when it was used before.</summary>
    private async Task<bool> ConsumeAsync(SsoIdentity identity, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await db.UsedSsoTokens.Where(t => t.ExpiresOnUtc < now).ExecuteDeleteAsync(ct).ConfigureAwait(false);

        var used = UsedSsoToken.Create(identity.ReplayKey, identity.ExpiresOnUtc < now ? now : identity.ExpiresOnUtc);
        db.UsedSsoTokens.Add(used);
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException)
        {
            db.Entry(used).State = EntityState.Detached;

            // Only the token's own row means a replay; any other failure is the database's, and stays an error.
            if (await db.UsedSsoTokens.AsNoTracking().AnyAsync(t => t.Id == identity.ReplayKey, ct).ConfigureAwait(false))
            {
                return false;
            }

            throw;
        }
    }

    private static CustomException Failed() =>
        new UnauthorizedException("single sign-on failed").Localized<IdentityResources>("Identity.SsoFailed");

    private ValueTask FailAsync(string subject, string reason, SignInCaller caller, CancellationToken ct) =>
        securityAudit.LoginFailedAsync(subject, caller.ClientId, reason, caller.IpAddress, ct);
}
