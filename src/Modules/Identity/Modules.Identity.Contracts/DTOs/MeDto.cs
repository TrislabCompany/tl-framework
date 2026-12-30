namespace Trislab.Modules.Identity.Contracts.DTOs;

/// <summary>
/// Who the signed-in user is in the token's tenant: what a front end shows in its header and checks before it
/// asks for a permission (ADR-015 of tl-product-ideas). The access token carries only the ids; everything a person
/// reads is here, cached on the server per user and tenant and cleared on every change.
/// </summary>
public sealed record MeDto(
    string Id,
    string TenantId,
    string Email,
    string? FirstName,
    string? LastName,
    string DisplayName,
    string? ImageUrl,
    string? Locale,
    IReadOnlyList<string> Roles,
    MeImpersonationDto? Impersonation);

/// <summary>Who is looking in as the user, while an impersonation is active.</summary>
public sealed record MeImpersonationDto(string ActorUserId, string ActorTenantId, string ActorDisplayName);
