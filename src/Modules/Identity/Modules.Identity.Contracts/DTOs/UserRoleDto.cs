namespace Trislab.Modules.Identity.Contracts.DTOs;

/// <summary>
/// A role and whether the user has it. <c>GET /identity/users/{id}/roles</c> returns one per role; the assignment
/// (<c>POST /identity/users/{id}/roles</c>) reads <see cref="RoleName"/> and <see cref="Enabled"/> only, so a
/// request may leave <see cref="RoleId"/> out.
/// </summary>
public class UserRoleDto
{
    public string RoleId { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Enabled { get; set; }
}