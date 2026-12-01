using FluentValidation;
using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Contracts.v1.Accounts;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Localization;
using Trislab.Modules.Identity.Services;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Trislab.Modules.Identity.Features.v1.Accounts;

public sealed class LockAccountCommandValidator : AbstractValidator<LockAccountCommand>
{
    public LockAccountCommandValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.Reason).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(500);
    }
}

public sealed class UnlockAccountCommandValidator : AbstractValidator<UnlockAccountCommand>
{
    public UnlockAccountCommandValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.Reason).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(500);
    }
}

/// <summary>
/// The product admin's lock and unlock of a global account (D-46 of tl-product-ideas). The account is global, so it is
/// read past the membership filter; the lock holds in every tenant.
/// </summary>
public sealed partial class AccountLockHandlers(
    ICurrentUser currentUser,
    IdentityDbContext db,
    IUserPermissionService permissions,
    IdentityAuditor auditor,
    TimeProvider timeProvider,
    ILogger<AccountLockHandlers> logger)
    : ICommandHandler<LockAccountCommand, Unit>, ICommandHandler<UnlockAccountCommand, Unit>
{
    public async ValueTask<Unit> Handle(LockAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var productAdminId = RequireProductAdmin();

        if (string.Equals(command.UserId, productAdminId, StringComparison.Ordinal))
        {
            throw new CustomException("you can't lock your own account", errors: null, System.Net.HttpStatusCode.BadRequest)
                .Localized<IdentityResources>("Identity.CannotLockOwnAccount");
        }

        var account = await FindAccountAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (account.LockedOnUtc is not null)
        {
            return Unit.Value;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var revoked = 0;
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            // A new security stamp: no session of the account can refresh, whatever happens to the session rows.
            account.LockedOnUtc = now;
            account.SecurityStamp = Guid.NewGuid().ToString();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            revoked = await SessionRevocation.RevokeAsync(
                db, account.Id, tenantId: null, productAdminId, "AccountLocked", now, cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);

        // The access tokens already out stop at once: the permissions they are checked against are gone.
        await permissions.InvalidatePermissionCacheAsync(account.Id, cancellationToken).ConfigureAwait(false);

        await auditor.WriteForAccountAsync(SecurityAction.AccountLocked, account.Id, nameof(SecurityAction.AccountLocked),
            new Dictionary<string, object?>
            {
                ["productAdminId"] = productAdminId,
                ["reason"] = command.Reason,
                ["sessionsRevoked"] = revoked,
            },
            AuditSeverity.Warning, alsoTenantId: MultitenancyConstants.Root.Id, ct: cancellationToken).ConfigureAwait(false);

        LogLocked(logger, account.Id, productAdminId, revoked);
        return Unit.Value;
    }

    public async ValueTask<Unit> Handle(UnlockAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var productAdminId = RequireProductAdmin();

        var account = await FindAccountAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (account.LockedOnUtc is null)
        {
            return Unit.Value;
        }

        account.LockedOnUtc = null;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await permissions.InvalidatePermissionCacheAsync(account.Id, cancellationToken).ConfigureAwait(false);

        await auditor.WriteForAccountAsync(SecurityAction.AccountUnlocked, account.Id, nameof(SecurityAction.AccountUnlocked),
            new Dictionary<string, object?>
            {
                ["productAdminId"] = productAdminId,
                ["reason"] = command.Reason,
            },
            AuditSeverity.Warning, alsoTenantId: MultitenancyConstants.Root.Id, ct: cancellationToken).ConfigureAwait(false);

        LogUnlocked(logger, account.Id, productAdminId);
        return Unit.Value;
    }

    private string RequireProductAdmin()
    {
        if (!currentUser.IsAuthenticated())
        {
            throw new UnauthorizedException();
        }

        // Root only: the permission is root-only already; the check keeps it so if a role is ever misconfigured.
        if (!string.Equals(currentUser.GetTenant(), MultitenancyConstants.Root.Id, StringComparison.Ordinal))
        {
            throw new ForbiddenException("locking an account is for the product admin")
                .Localized<IdentityResources>("Identity.ProductAdminOnly");
        }

        return currentUser.GetUserId().ToString();
    }

    private async Task<TrislabUser> FindAccountAsync(string userId, CancellationToken ct) =>
        await db.Users
            .IgnoreQueryFilters([IdentityDbContext.MembershipFilter])
            .FirstOrDefaultAsync(u => u.Id == userId, ct)
            .ConfigureAwait(false)
        ?? throw new NotFoundException("user not found").Localized<IdentityResources>("Identity.UserNotFound");

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account {UserId} locked by the product admin {ProductAdminId}; {SessionsRevoked} sessions revoked")]
    private static partial void LogLocked(ILogger logger, string userId, string productAdminId, int sessionsRevoked);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account {UserId} unlocked by the product admin {ProductAdminId}")]
    private static partial void LogUnlocked(ILogger logger, string userId, string productAdminId);
}
