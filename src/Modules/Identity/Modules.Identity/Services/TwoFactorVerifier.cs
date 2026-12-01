using System.Net;
using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Localization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace Trislab.Modules.Identity.Services;

/// <summary>
/// The account's second factor, for every way of signing in (password, SSO). A missing code is
/// <c>Identity.TwoFactorRequired</c>; a wrong one is <c>Identity.TwoFactorInvalid</c> and counts as a failed attempt,
/// so guessing codes locks the account out like guessing passwords. Only a right code resets the count: the first
/// factor alone (a right password, a provider's sign-in) never does for an account with a second factor.
/// </summary>
public sealed partial class TwoFactorVerifier(
    UserManager<TrislabUser> userManager,
    IdentityAuditor auditor,
    ILogger<TwoFactorVerifier> logger)
{
    public async Task VerifyOrThrowAsync(TrislabUser user, string? twoFactorCode)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrWhiteSpace(twoFactorCode))
        {
            throw new CustomException(
                "two_factor_required: An authenticator code is required to complete sign-in.",
                errors: null,
                HttpStatusCode.Unauthorized)
                .Localized<IdentityResources>("Identity.TwoFactorRequired");
        }

        if (userManager.SupportsUserLockout && await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            throw Locked();
        }

        var valid = await userManager.VerifyTwoFactorTokenAsync(
            user,
            userManager.Options.Tokens.AuthenticatorTokenProvider,
            twoFactorCode).ConfigureAwait(false);

        if (!valid)
        {
            LogInvalidCode(logger, user.Id);
            if (userManager.SupportsUserLockout)
            {
                await userManager.AccessFailedAsync(user).ConfigureAwait(false);
                if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
                {
                    LogLockedOut(logger, user.Id);
                    await auditor.WriteForAccountAsync(
                        SecurityAction.AccountLockedOut, user.Id, "TooManyFailedTwoFactorCodes",
                        severity: AuditSeverity.Warning).ConfigureAwait(false);
                    throw Locked();
                }
            }

            throw new UnauthorizedException("two_factor_invalid: The authenticator code is invalid or expired.")
                .Localized<IdentityResources>("Identity.TwoFactorInvalid");
        }

        if (userManager.SupportsUserLockout && await userManager.GetAccessFailedCountAsync(user).ConfigureAwait(false) > 0)
        {
            await userManager.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
        }
    }

    private static CustomException Locked() =>
        new CustomException(
            "Account is temporarily locked due to too many failed login attempts. Try again later.",
            errors: null,
            HttpStatusCode.Locked)
            .Localized<IdentityResources>("Identity.AccountLocked");

    [LoggerMessage(Level = LogLevel.Warning, Message = "Invalid two-factor code for user {UserId}")]
    private static partial void LogInvalidCode(ILogger logger, string userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account {UserId} locked out after too many wrong two-factor codes")]
    private static partial void LogLockedOut(ILogger logger, string userId);
}
