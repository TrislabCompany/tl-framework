namespace Trislab.Modules.Identity.Contracts.DTOs;

/// <summary>
/// A tenant's machine identity (ADR-015 of tl-product-ideas): it holds roles like a member and signs in only with an
/// API key, which it exchanges for a short access token. It has no password and no e-mail.
/// </summary>
public sealed record ServiceAccountDto(
    string Id,
    string Name,
    bool IsActive,
    DateTime CreatedOnUtc,
    IReadOnlyList<string> Roles,
    IReadOnlyList<ApiKeyDto> Keys);

/// <summary>An API key, without its secret: the prefix is what a person recognizes it by.</summary>
public sealed record ApiKeyDto(
    Guid Id,
    string Name,
    string Prefix,
    DateTime CreatedOnUtc,
    DateTime ExpiresAtUtc,
    DateTime? LastUsedAtUtc,
    DateTime? RevokedAtUtc);

/// <summary>A new key and its secret, shown once: only a hash is stored.</summary>
public sealed record CreatedApiKeyDto(ApiKeyDto Key, string Secret);

/// <summary>The access token a key was exchanged for. There is no refresh token: exchange the key again.</summary>
public sealed record ApiKeyTokenResponse(string AccessToken, DateTime AccessTokenExpiresAt);
