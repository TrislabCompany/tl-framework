using System.Security.Claims;

namespace Trislab.Modules.Identity.Contracts.DTOs;

/// <summary>
/// The claims of a member's access token in one tenant, and the two facts about the account that a caller records
/// next to it (an audit, an impersonation request). The token itself never carries the e-mail or the name.
/// </summary>
public sealed record UserTokenClaims(string Subject, IReadOnlyList<Claim> Claims, string Email, string DisplayName);
