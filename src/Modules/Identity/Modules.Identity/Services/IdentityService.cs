using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Eventing.Abstractions;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Localization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;

namespace Trislab.Modules.Identity.Services;

public sealed class IdentityService : IIdentityService
{
    /// <summary>
    /// Claim with a short hash of the account's security stamp. A password, second-factor or stamp change makes
    /// it stale, which ends the sessions and stops tenant switches made with older tokens.
    /// </summary>
    public const string SecurityStampClaim = "sst";

    /// <summary>The id of the session an access token belongs to. A tenant switch needs that session to be live.</summary>
    public const string SessionClaim = "sess";

    // A real PBKDF2 hash of a random password, verified when the e-mail is unknown, so an unknown address costs
    // the same time as a wrong password and the timing does not reveal which addresses have accounts.
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<TrislabUser>().HashPassword(new TrislabUser(), Guid.NewGuid().ToString("N")));

    private readonly UserManager<TrislabUser> _userManager;
    private readonly IdentityAuditor _auditor;
    private readonly ILogger<IdentityService> _logger;
    private readonly IEventTenantScope _tenantScope;
    private readonly IServiceScopeFactory _scopeFactory;

    public IdentityService(
        UserManager<TrislabUser> userManager,
        ILogger<IdentityService> logger,
        IEventTenantScope tenantScope,
        IServiceScopeFactory scopeFactory,
        IdentityAuditor auditor)
    {
        _auditor = auditor;
        _userManager = userManager;
        _logger = logger;
        _tenantScope = tenantScope;
        _scopeFactory = scopeFactory;
    }

    public async Task<string> ValidateCredentialsAsync(string email, string password, string? twoFactorCode = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(password);

        var user = await FindAndValidateUserByCredentialsAsync(email, password);

        if (!user.EmailConfirmed)
        {
            throw new UnauthorizedException("email not confirmed")
                .Localized<IdentityResources>("Identity.EmailNotConfirmed");
        }

        if (user.TwoFactorEnabled)
        {
            await VerifyTwoFactorOrThrowAsync(user, twoFactorCode);
        }

        return user.Id;
    }

    private async Task VerifyTwoFactorOrThrowAsync(TrislabUser user, string? twoFactorCode)
    {
        if (string.IsNullOrWhiteSpace(twoFactorCode))
        {
            throw new CustomException(
                "two_factor_required: An authenticator code is required to complete sign-in.",
                errors: null,
                HttpStatusCode.Unauthorized)
                .Localized<IdentityResources>("Identity.TwoFactorRequired");
        }

        var valid = await _userManager.VerifyTwoFactorTokenAsync(
            user,
            _userManager.Options.Tokens.AuthenticatorTokenProvider,
            twoFactorCode);

        if (!valid)
        {
            _logger.LogWarning("Invalid two-factor code for user {UserId}", user.Id);
            throw new UnauthorizedException("two_factor_invalid: The authenticator code is invalid or expired.")
                .Localized<IdentityResources>("Identity.TwoFactorInvalid");
        }
    }

    public async Task<UserTokenClaims?>
        BuildClaimsForUserAsync(string userId, string tenantId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(userId);
        ArgumentNullException.ThrowIfNull(tenantId);

        // Roles, groups and the membership are tenant-scoped, so read them in the target tenant's own scope:
        // the tenant filters then do the isolation, whatever tenant the current request is in.
        UserTokenClaims? result = null;
        await _tenantScope.ExecuteAsync(tenantId, async token =>
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            result = await BuildClaimsInScopeAsync(scope.ServiceProvider, userId, tenantId, token).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// Builds a member's claims with the services of a scope that is already in <paramref name="tenantId"/>.
    /// Returns null when the user is not a member there; a deactivated membership throws a 401.
    /// </summary>
    internal static async Task<UserTokenClaims?> BuildClaimsInScopeAsync(
        IServiceProvider services, string userId, string tenantId, CancellationToken ct)
    {
        var member = await FindMemberInScopeAsync(services.GetRequiredService<IdentityDbContext>(), userId, ct).ConfigureAwait(false);
        if (member?.User is not { } user)
        {
            return null;
        }

        if (!member.Value.IsActive)
        {
            throw new UnauthorizedException("user is deactivated")
                .Localized<IdentityResources>("Identity.UserDeactivated");
        }

        // Every token goes through here (a sign-in, a refresh, a tenant switch, an API key, an impersonation).
        if (user.LockedOnUtc is not null)
        {
            throw new UnauthorizedException("account locked")
                .Localized<IdentityResources>("Identity.AccountLockedByProductAdmin");
        }

        // Roles and permissions are never in the token: the server reads them from the database (cached), the front
        // ends from /identity/me and /identity/permissions (D-46 of tl-product-ideas).
        return new UserTokenClaims(
            user.Id,
            CreateBasicClaims(user, tenantId),
            user.Email ?? string.Empty,
            Caching.UserInfo.DisplayNameOf(user.FirstName, user.LastName, user.Email));
    }

    /// <summary>The user's membership in the current tenant scope (the tenant filter does the isolation), or null.</summary>
    internal static async Task<(bool IsActive, TrislabUser? User)?> FindMemberInScopeAsync(
        IdentityDbContext db, string userId, CancellationToken ct)
    {
        var member = await db.TenantMemberships
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .Select(m => new { m.IsActive, m.User })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return member?.User is null ? null : (member.IsActive, member.User);
    }

    private async Task<TrislabUser> FindAndValidateUserByCredentialsAsync(string email, string password)
    {
        // The store looks e-mail up across all accounts: an account is global, not a tenant's.
        var user = await _userManager.FindByEmailAsync(email.Trim().Normalize());

        // An invited account whose owner hasn't accepted yet has no password: it answers exactly like an unknown
        // address (the same dummy hash work, no failed-attempt count), so the timing doesn't reveal it either.
        if (user is null || string.IsNullOrEmpty(user.PasswordHash))
        {
            // Generic 401 — never confirm or deny account existence from this path, not even by the timing.
            _userManager.PasswordHasher.VerifyHashedPassword(new TrislabUser(), DummyHash.Value, password);
            throw new UnauthorizedException();
        }

        // A locked account answers like a wrong password unless the password is right, so a lockout does not reveal
        // that the address has an account. Its owner, who knows the password, learns about the lockout.
        if (_userManager.SupportsUserLockout && await _userManager.IsLockedOutAsync(user))
        {
            _logger.LogWarning("Login attempted for locked account {UserId}", user.Id);
            if (!await _userManager.CheckPasswordAsync(user, password))
            {
                throw new UnauthorizedException();
            }

            throw new CustomException(
                "Account is temporarily locked due to too many failed login attempts. Try again later.",
                errors: null,
                HttpStatusCode.Locked)
                .Localized<IdentityResources>("Identity.AccountLocked");
        }

        if (!await _userManager.CheckPasswordAsync(user, password))
        {
            if (_userManager.SupportsUserLockout)
            {
                await _userManager.AccessFailedAsync(user);
                if (await _userManager.IsLockedOutAsync(user))
                {
                    _logger.LogWarning(
                        "Account {UserId} locked out after exceeding failed login threshold.",
                        user.Id);
                    await _auditor.WriteForAccountAsync(
                        SecurityAction.AccountLockedOut, user.Id, "TooManyFailedSignIns",
                        severity: AuditSeverity.Warning).ConfigureAwait(false);
                }
            }
            throw new UnauthorizedException();
        }

        // Successful authentication resets the failed-attempt counter.
        if (_userManager.SupportsUserLockout && await _userManager.GetAccessFailedCountAsync(user) > 0)
        {
            await _userManager.ResetAccessFailedCountAsync(user);
        }

        return user;
    }

    public async Task<string?> GetDisplayNameAsync(string userId, string tenantId, CancellationToken ct = default)
    {
        // UserInfoService is the module's own (internal) cache, so this public service resolves it per call.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var info = await scope.ServiceProvider.GetRequiredService<UserInfoService>()
            .GetAsync(userId, tenantId, ct).ConfigureAwait(false);
        return info?.DisplayName();
    }

    /// <summary>A short, one-way hash of a security stamp: enough to compare, nothing to learn from.</summary>
    public static string StampHash(string? securityStamp) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(securityStamp ?? string.Empty)).AsSpan(0, 8));

    /// <summary>
    /// The claims every access token starts with: its id, the user, the tenant and the security stamp. The session
    /// (<see cref="SessionClaim"/>) and, while impersonating, the actor are added by the caller. Nothing a person
    /// reads (e-mail, name, phone, image, language) and no role is in the token (D-46 of tl-product-ideas): the
    /// server reads them from the user store, cached, and the front ends from <c>GET /identity/me</c>.
    /// </summary>
    internal static List<Claim> CreateBasicClaims(TrislabUser user, string tenantId) =>
    [
        new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        // The bearer handler maps `sub` to ClaimTypes.NameIdentifier on the way in, which GetUserId() reads.
        new(JwtRegisteredClaimNames.Sub, user.Id),
        new(ClaimConstants.Tenant, tenantId),
        new(SecurityStampClaim, StampHash(user.SecurityStamp)),
    ];
}
