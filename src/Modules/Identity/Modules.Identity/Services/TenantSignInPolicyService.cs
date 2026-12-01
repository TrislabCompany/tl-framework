using System.Net;
using Trislab.Framework.Core.Exceptions;
using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Localization;
using Microsoft.EntityFrameworkCore;

namespace Trislab.Modules.Identity.Services;

/// <summary>How a session signed in, as <see cref="Domain.UserSession.SignInMethod"/> records it.</summary>
public static class SignInMethods
{
    /// <summary>An e-mail address and a password.</summary>
    public const string Password = "password";

    private const string SsoPrefix = "sso:";

    /// <summary>A provider's sign-in; provider names are compared without case.</summary>
    public static string Sso(string provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        return SsoPrefix + provider.Trim().ToLowerInvariant();
    }

    /// <summary>The provider of an SSO sign-in, or null for any other method.</summary>
    public static string? ProviderOf(string? method) =>
        method is not null && method.StartsWith(SsoPrefix, StringComparison.Ordinal) ? method[SsoPrefix.Length..] : null;
}

/// <summary>
/// Reads a tenant's sign-in policy (<see cref="Domain.TenantSignInPolicy"/>). Every step that opens a tenant asks it:
/// the sign-in, the tenant choice, a switch and every refresh, and accepting an invitation with a password.
/// </summary>
public sealed class TenantSignInPolicyService(IdentityDbContext db)
{
    /// <summary>The provider the tenant requires, or null.</summary>
    public Task<string?> GetRequiredProviderAsync(string tenantId, CancellationToken ct) =>
        db.TenantSignInPolicies.AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .Select(p => p.RequiredSsoProvider)
            .FirstOrDefaultAsync(ct);

    /// <summary>The required provider of each of these tenants that requires one.</summary>
    public async Task<Dictionary<string, string>> GetRequiredProvidersAsync(IReadOnlyCollection<string> tenantIds, CancellationToken ct)
    {
        if (tenantIds.Count == 0)
        {
            return [];
        }

        var rows = await db.TenantSignInPolicies.AsNoTracking()
            .Where(p => tenantIds.Contains(p.TenantId) && p.RequiredSsoProvider != null)
            .Select(p => new { p.TenantId, p.RequiredSsoProvider })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return rows.ToDictionary(r => r.TenantId, r => r.RequiredSsoProvider!, StringComparer.Ordinal);
    }

    /// <summary>Whether a session signed in by <paramref name="method"/> may open a tenant that requires this provider.</summary>
    public static bool Allows(string? requiredProvider, string? method) =>
        requiredProvider is null || string.Equals(method, SignInMethods.Sso(requiredProvider), StringComparison.Ordinal);

    /// <summary>Throws <see cref="SsoRequired"/> unless the method may open the tenant.</summary>
    public async Task EnsureAllowedAsync(string tenantId, string? method, CancellationToken ct)
    {
        var required = await GetRequiredProviderAsync(tenantId, ct).ConfigureAwait(false);
        if (!Allows(required, method))
        {
            throw SsoRequired(required!);
        }
    }

    /// <summary>
    /// A 403 that names the provider in <c>errors[0]</c>, so the front end can send the user to that provider's
    /// sign-in. Only a caller who already proved who they are gets it.
    /// </summary>
    public static CustomException SsoRequired(string provider) =>
        new CustomException("this tenant signs in with single sign-on only", [provider], HttpStatusCode.Forbidden)
            .Localized<IdentityResources>("Identity.SsoRequired");
}
