using Trislab.Framework.Core.Context;
using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Eventing.Abstractions;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Identity.Contracts.Authorization;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Contracts.Services;
using Trislab.Modules.Identity.Contracts.v1.ServiceAccounts;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Trislab.Modules.Identity.Localization;
using Trislab.Modules.Identity.Services;
using Mediator;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Trislab.Modules.Identity.Features.v1.ServiceAccounts;

/// <summary>
/// Machine access (ADR-015 of tl-product-ideas). A service account is an account flagged <see cref="TrislabUser.IsServiceAccount"/>
/// with a membership in one tenant: it holds roles and groups like a member, so permissions, caching and
/// <c>/identity/me</c> work unchanged. It has no password; it signs in only by exchanging an API key.
/// </summary>
internal static class ServiceAccountStore
{
    /// <summary>The access token a key buys: short, because a revoked key's token lives until it expires.</summary>
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(15);

    public static string TenantOf(ITenantAccessor tenant) =>
        tenant.TenantInfo?.Id ?? throw new UnauthorizedException("missing tenant context").Localized("Error.InvalidTenant");

    /// <summary>The tenant's service account (the membership filter keeps other tenants' out), or a 404.</summary>
    public static async Task<TrislabUser> FindAsync(IdentityDbContext db, string id, CancellationToken ct) =>
        await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.IsServiceAccount, ct).ConfigureAwait(false)
        ?? throw new NotFoundException("service account not found").Localized<IdentityResources>("Identity.ServiceAccountNotFound");

    public static async Task<List<ServiceAccountDto>> ListAsync(
        IdentityDbContext db, UserManager<TrislabUser> userManager, string tenantId, string? onlyId, CancellationToken ct)
    {
        var accounts = await db.Users.AsNoTracking()
            .Where(u => u.IsServiceAccount && (onlyId == null || u.Id == onlyId))
            .Select(u => new
            {
                User = u,
                Membership = db.TenantMemberships.Where(m => m.UserId == u.Id).Select(m => new { m.IsActive, m.CreatedOnUtc }).First(),
            })
            .OrderBy(a => a.User.FirstName)
            .ToListAsync(ct).ConfigureAwait(false);

        var ids = accounts.Select(a => a.User.Id).ToList();
        var keys = await db.ApiKeys.AsNoTracking()
            .Where(k => k.TenantId == tenantId && ids.Contains(k.ServiceAccountId))
            .OrderByDescending(k => k.CreatedOnUtc)
            .ToListAsync(ct).ConfigureAwait(false);

        var result = new List<ServiceAccountDto>(accounts.Count);
        foreach (var account in accounts)
        {
            var roles = await userManager.GetRolesAsync(account.User).ConfigureAwait(false);
            result.Add(new ServiceAccountDto(
                account.User.Id,
                account.User.FirstName ?? string.Empty,
                account.Membership.IsActive,
                account.Membership.CreatedOnUtc,
                [.. roles.Order(StringComparer.Ordinal)],
                [.. keys.Where(k => k.ServiceAccountId == account.User.Id).Select(ToDto)]));
        }

        return result;
    }

    public static ApiKeyDto ToDto(ApiKey key) =>
        new(key.Id, key.Name, key.Prefix, key.CreatedOnUtc, key.ExpiresAtUtc, key.LastUsedAtUtc, key.RevokedAtUtc);
}

public sealed class GetServiceAccountsQueryHandler(
    IdentityDbContext db, UserManager<TrislabUser> userManager, ITenantAccessor tenant)
    : IQueryHandler<GetServiceAccountsQuery, List<ServiceAccountDto>>
{
    public async ValueTask<List<ServiceAccountDto>> Handle(GetServiceAccountsQuery query, CancellationToken cancellationToken) =>
        await ServiceAccountStore.ListAsync(db, userManager, ServiceAccountStore.TenantOf(tenant), onlyId: null, cancellationToken)
            .ConfigureAwait(false);
}

public sealed class CreateServiceAccountCommandHandler(
    IdentityDbContext db,
    UserManager<TrislabUser> userManager,
    RoleManager<TrislabRole> roleManager,
    IUserRoleService userRoles,
    IUserPermissionService permissions,
    ITenantAccessor tenant,
    ICurrentUser currentUser,
    IdentityAuditor auditor)
    : ICommandHandler<CreateServiceAccountCommand, ServiceAccountDto>
{
    public async ValueTask<ServiceAccountDto> Handle(CreateServiceAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tenantId = ServiceAccountStore.TenantOf(tenant);
        var actorId = currentUser.GetUserId().ToString();
        var roles = (command.Roles ?? []).Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct(StringComparer.Ordinal).ToList();

        // Giving roles is what /users/{id}/roles needs: a key acts with its account's roles, so creating one must not
        // be a way around that permission.
        if (roles.Count > 0 && !await permissions.HasPermissionAsync(actorId, IdentityPermissions.Users.ManageRoles, cancellationToken).ConfigureAwait(false))
        {
            throw new ForbiddenException("giving roles needs the permission to manage user roles")
                .Localized<IdentityResources>("Identity.ServiceAccountRolesForbidden");
        }

        foreach (var role in roles)
        {
            if (await roleManager.FindByNameAsync(role).ConfigureAwait(false) is null)
            {
                throw new CustomException($"role '{role}' does not exist", errors: null, System.Net.HttpStatusCode.BadRequest)
                    .Localized<IdentityResources>("Identity.RoleNotFound");
            }
        }

        // A machine identity: no password, and an address in the reserved .invalid domain that receives no mail.
        var id = Guid.NewGuid().ToString();
        var account = new TrislabUser
        {
            Id = id,
            UserName = $"svc-{id}",
            Email = $"svc-{id}@service-accounts.invalid",
            EmailConfirmed = true,
            FirstName = command.Name.Trim(),
            IsServiceAccount = true,
        };
        var created = await userManager.CreateAsync(account).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            throw new CustomException("service account not created", created.Errors.Select(e => e.Description).ToList())
                .Localized<IdentityResources>("Identity.OperationFailed");
        }

        db.TenantMemberships.Add(TenantMembership.CreateAccepted(id, tenantId));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The same path as a person's roles: audited (RoleAssigned) and the permission cache cleared.
        if (roles.Count > 0)
        {
            await userRoles.AssignRolesAsync(
                id, [.. roles.Select(r => new UserRoleDto { RoleName = r, Enabled = true })], cancellationToken).ConfigureAwait(false);
        }

        await auditor.WriteAsync(SecurityAction.ServiceAccountCreated, id, nameof(SecurityAction.ServiceAccountCreated),
            new Dictionary<string, object?> { ["name"] = account.FirstName, ["roles"] = roles, ["actorId"] = actorId },
            ct: cancellationToken).ConfigureAwait(false);

        return (await ServiceAccountStore.ListAsync(db, userManager, tenantId, id, cancellationToken).ConfigureAwait(false)).Single();
    }
}

public sealed class DeleteServiceAccountCommandHandler(
    IdentityDbContext db,
    IUserPermissionService permissions,
    ITenantAccessor tenant,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IdentityAuditor auditor)
    : ICommandHandler<DeleteServiceAccountCommand, Unit>
{
    public async ValueTask<Unit> Handle(DeleteServiceAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tenantId = ServiceAccountStore.TenantOf(tenant);
        var account = await ServiceAccountStore.FindAsync(db, command.Id, cancellationToken).ConfigureAwait(false);
        var actorId = currentUser.GetUserId().ToString();
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // Deactivated, not removed: the audit trail keeps naming it. Its keys stop at once, and the membership
        // makes any token it still holds carry no permission.
        var membership = await db.TenantMemberships.FirstAsync(m => m.UserId == account.Id, cancellationToken).ConfigureAwait(false);
        membership.Deactivate(actorId, "ServiceAccountDeleted");
        var keys = await db.ApiKeys
            .Where(k => k.TenantId == tenantId && k.ServiceAccountId == account.Id && k.RevokedAtUtc == null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var key in keys)
        {
            key.Revoke(now, actorId);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await permissions.InvalidatePermissionCacheAsync(account.Id, cancellationToken).ConfigureAwait(false);

        await auditor.WriteAsync(SecurityAction.ServiceAccountDeleted, account.Id, nameof(SecurityAction.ServiceAccountDeleted),
            new Dictionary<string, object?> { ["name"] = account.FirstName, ["keysRevoked"] = keys.Count, ["actorId"] = actorId },
            ct: cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

public sealed class CreateApiKeyCommandHandler(
    IdentityDbContext db,
    ITenantAccessor tenant,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IdentityAuditor auditor)
    : ICommandHandler<CreateApiKeyCommand, CreatedApiKeyDto>
{
    public async ValueTask<CreatedApiKeyDto> Handle(CreateApiKeyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tenantId = ServiceAccountStore.TenantOf(tenant);
        var account = await ServiceAccountStore.FindAsync(db, command.ServiceAccountId, cancellationToken).ConfigureAwait(false);
        var active = await db.TenantMemberships.AnyAsync(m => m.UserId == account.Id && m.IsActive, cancellationToken).ConfigureAwait(false);
        if (!active)
        {
            throw new CustomException("the service account is deleted", errors: null, System.Net.HttpStatusCode.Conflict)
                .Localized<IdentityResources>("Identity.ServiceAccountInactive");
        }

        var actorId = currentUser.GetUserId().ToString();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var (key, secret) = ApiKey.Create(tenantId, account.Id, command.Name.Trim(), now, now.AddDays(command.ExpiresInDays), actorId);
        db.ApiKeys.Add(key);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await auditor.WriteAsync(SecurityAction.ApiKeyCreated, account.Id, nameof(SecurityAction.ApiKeyCreated),
            new Dictionary<string, object?> { ["keyId"] = key.Id, ["prefix"] = key.Prefix, ["expiresAtUtc"] = key.ExpiresAtUtc, ["actorId"] = actorId },
            ct: cancellationToken).ConfigureAwait(false);

        return new CreatedApiKeyDto(ServiceAccountStore.ToDto(key), secret);
    }
}

public sealed class RevokeApiKeyCommandHandler(
    IdentityDbContext db,
    ITenantAccessor tenant,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IdentityAuditor auditor)
    : ICommandHandler<RevokeApiKeyCommand, Unit>
{
    public async ValueTask<Unit> Handle(RevokeApiKeyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tenantId = ServiceAccountStore.TenantOf(tenant);
        var key = await db.ApiKeys
            .FirstOrDefaultAsync(k => k.Id == command.KeyId && k.TenantId == tenantId && k.ServiceAccountId == command.ServiceAccountId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("api key not found").Localized<IdentityResources>("Identity.ApiKeyNotFound");

        if (key.RevokedAtUtc is not null)
        {
            return Unit.Value;
        }

        var actorId = currentUser.GetUserId().ToString();
        key.Revoke(timeProvider.GetUtcNow().UtcDateTime, actorId);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await auditor.WriteAsync(SecurityAction.ApiKeyRevoked, key.ServiceAccountId, nameof(SecurityAction.ApiKeyRevoked),
            new Dictionary<string, object?> { ["keyId"] = key.Id, ["prefix"] = key.Prefix, ["actorId"] = actorId },
            ct: cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

public sealed partial class ExchangeApiKeyCommandHandler(
    IdentityDbContext db,
    IEventTenantScope tenantScope,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<ExchangeApiKeyCommandHandler> logger)
    : ICommandHandler<ExchangeApiKeyCommand, ApiKeyTokenResponse>
{
    public async ValueTask<ApiKeyTokenResponse> Handle(ExchangeApiKeyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // Every refusal is the same 401, so the answer never says whether a key exists.
        var prefix = ApiKey.PrefixOf(command.ApiKey);
        var key = prefix is null
            ? null
            : await db.ApiKeys.AsNoTracking().FirstOrDefaultAsync(k => k.Prefix == prefix, cancellationToken).ConfigureAwait(false);
        if (key is null)
        {
            LogUnknownKey(logger);
            throw Refused();
        }

        var refusal = key.RefusalOf(command.ApiKey, now);

        ApiKeyTokenResponse? issued = null;
        await tenantScope.ExecuteAsync(key.TenantId, async token =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var auditor = services.GetRequiredService<IdentityAuditor>();

            UserTokenClaims? claims = null;
            if (refusal is null)
            {
                try
                {
                    // The same claims as a person's token, in the key's tenant; a deactivated account is refused.
                    claims = await IdentityService.BuildClaimsInScopeAsync(services, key.ServiceAccountId, key.TenantId, token).ConfigureAwait(false);
                }
                catch (UnauthorizedException)
                {
                    claims = null;
                }

                refusal = claims is null ? "AccountInactive" : null;
            }

            if (refusal is not null || claims is null)
            {
                await auditor.WriteAsync(SecurityAction.ApiKeyRejected, key.ServiceAccountId, nameof(SecurityAction.ApiKeyRejected),
                    new Dictionary<string, object?> { ["keyId"] = key.Id, ["prefix"] = key.Prefix, ["reason"] = refusal ?? "AccountInactive" },
                    severity: AuditSeverity.Warning, ct: token).ConfigureAwait(false);
                return;
            }

            var (accessToken, expiresAt) = await services.GetRequiredService<ITokenService>()
                .IssueAccessOnlyAsync(claims.Subject, claims.Claims, ServiceAccountStore.TokenLifetime, token).ConfigureAwait(false);
            await services.GetRequiredService<IdentityDbContext>().ApiKeys
                .Where(k => k.Id == key.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(k => k.LastUsedAtUtc, now), token).ConfigureAwait(false);
            issued = new ApiKeyTokenResponse(accessToken, expiresAt);
        }, cancellationToken).ConfigureAwait(false);

        return issued ?? throw Refused();
    }

    private static UnauthorizedException Refused() =>
        (UnauthorizedException)new UnauthorizedException("api key is invalid, expired or revoked")
            .Localized<IdentityResources>("Identity.ApiKeyInvalid");

    [LoggerMessage(Level = LogLevel.Warning, Message = "An API key with an unknown prefix was presented")]
    private static partial void LogUnknownKey(ILogger logger);
}
