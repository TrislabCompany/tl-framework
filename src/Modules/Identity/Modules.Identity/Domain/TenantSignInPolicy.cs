using Trislab.Framework.Core.Domain;

namespace Trislab.Modules.Identity.Domain;

/// <summary>
/// How a tenant's members sign in (ADR-015 of tl-product-ideas): with <see cref="RequiredSsoProvider"/> set, only a
/// session signed in by that provider opens the tenant; a password session never does. One row per tenant, keyed by
/// the tenant's id. Global, because every sign-in step reads it before a tenant is chosen.
/// </summary>
public sealed class TenantSignInPolicy : IGlobalEntity
{
    public string TenantId { get; private set; } = default!;

    /// <summary>The provider's name (lower case), or null when a password sign-in is allowed too.</summary>
    public string? RequiredSsoProvider { get; private set; }

    public DateTime UpdatedOnUtc { get; private set; }

    public string UpdatedBy { get; private set; } = default!;

    private TenantSignInPolicy() { } // EF Core

    public static TenantSignInPolicy Create(string tenantId) => new() { TenantId = tenantId };

    public void Require(string? provider, string updatedBy, DateTime nowUtc)
    {
        RequiredSsoProvider = provider;
        UpdatedBy = updatedBy;
        UpdatedOnUtc = nowUtc;
    }
}
