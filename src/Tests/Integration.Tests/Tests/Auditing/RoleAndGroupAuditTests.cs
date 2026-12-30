using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Auditing.Persistence;

namespace Integration.Tests.Tests.Auditing;

/// <summary>
/// Every change to a role, its permissions, a group or its members is a security event (ADR-015 of tl-product-ideas):
/// the tenant's audit trail names the action, the role or group, and who did it.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class RoleAndGroupAuditTests
{
    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public RoleAndGroupAuditTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task RoleChanges_Should_BeAudited()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var uniqueId = Guid.NewGuid().ToString("N")[..8];

        var created = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/roles",
            new { id = string.Empty, name = $"AuditRole-{uniqueId}", description = "Audited" });
        created.IsSuccessStatusCode.ShouldBeTrue(await created.Content.ReadAsStringAsync());
        var role = await created.DeserializeAsync<RoleDto>();
        await WaitForAuditAsync(SecurityAction.RoleCreated, role.Id);

        var permissions = await client.PutAsJsonAsync($"{TestConstants.IdentityBasePath}/{role.Id}/permissions",
            new { roleId = role.Id, permissions = new[] { "Permissions.AuditTrails.View" } });
        permissions.IsSuccessStatusCode.ShouldBeTrue(await permissions.Content.ReadAsStringAsync());
        var changed = await WaitForAuditAsync(SecurityAction.RolePermissionsChanged, role.Id);
        changed.ShouldContain("Permissions.AuditTrails.View");

        var renamed = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/roles",
            new { id = role.Id, name = $"AuditRole-{uniqueId}-renamed", description = "Audited" });
        renamed.IsSuccessStatusCode.ShouldBeTrue(await renamed.Content.ReadAsStringAsync());
        await WaitForAuditAsync(SecurityAction.RoleUpdated, role.Id);

        var deleted = await client.DeleteAsync(new Uri($"{TestConstants.IdentityBasePath}/roles/{role.Id}", UriKind.Relative));
        deleted.IsSuccessStatusCode.ShouldBeTrue(await deleted.Content.ReadAsStringAsync());
        await WaitForAuditAsync(SecurityAction.RoleDeleted, role.Id);
    }

    [Fact]
    public async Task FailedOrEmptyRoleChanges_Should_NotBeAudited()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var name = $"AuditOnce-{Guid.NewGuid().ToString("N")[..8]}";
        var created = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/roles",
            new { id = string.Empty, name, description = "Once" });
        var role = await created.DeserializeAsync<RoleDto>();
        await WaitForAuditAsync(SecurityAction.RoleCreated, role.Id);

        // A second role with the same name fails, and saving the role unchanged changes nothing: neither is audited.
        var duplicate = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/roles",
            new { id = string.Empty, name, description = "Twice" });
        duplicate.IsSuccessStatusCode.ShouldBeFalse();
        var unchanged = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/roles",
            new { id = role.Id, name, description = "Once" });
        unchanged.IsSuccessStatusCode.ShouldBeTrue(await unchanged.Content.ReadAsStringAsync());

        (await CountAsync(SecurityAction.RoleCreated, name)).ShouldBe(1);
        (await CountAsync(SecurityAction.RoleUpdated, role.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task GroupChanges_Should_BeAudited()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var uniqueId = Guid.NewGuid().ToString("N")[..8];
        var user = await TestUsers.InviteAndAcceptAsync(_factory, client, "member", "GroupAudit", "Test");
        var roleResponse = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/roles",
            new { id = string.Empty, name = $"GroupAuditRole-{uniqueId}", description = "For the group" });
        var role = await roleResponse.DeserializeAsync<RoleDto>();

        var created = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/groups",
            new { name = $"AuditGroup-{uniqueId}", description = "Audited", isDefault = false, roleIds = new List<string>() });
        created.IsSuccessStatusCode.ShouldBeTrue(await created.Content.ReadAsStringAsync());
        var group = await created.DeserializeAsync<GroupDto>();
        var groupId = group.Id.ToString();
        await WaitForAuditAsync(SecurityAction.GroupCreated, groupId);

        var updated = await client.PutAsJsonAsync($"{TestConstants.IdentityBasePath}/groups/{group.Id}",
            new { id = group.Id, name = $"AuditGroup-{uniqueId}", description = "Audited", isDefault = false, roleIds = new[] { role.Id } });
        updated.IsSuccessStatusCode.ShouldBeTrue(await updated.Content.ReadAsStringAsync());
        (await WaitForAuditAsync(SecurityAction.GroupUpdated, groupId)).ShouldContain(role.Id);

        var added = await client.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/groups/{group.Id}/members",
            new { userIds = new[] { user.UserId } });
        added.IsSuccessStatusCode.ShouldBeTrue(await added.Content.ReadAsStringAsync());
        (await WaitForAuditAsync(SecurityAction.GroupMembersAdded, groupId)).ShouldContain(user.UserId, Case.Insensitive);

        var removed = await client.DeleteAsync(new Uri($"{TestConstants.IdentityBasePath}/groups/{group.Id}/members/{user.UserId}", UriKind.Relative));
        removed.IsSuccessStatusCode.ShouldBeTrue(await removed.Content.ReadAsStringAsync());
        await WaitForAuditAsync(SecurityAction.GroupMemberRemoved, groupId);

        var deleted = await client.DeleteAsync(new Uri($"{TestConstants.IdentityBasePath}/groups/{group.Id}", UriKind.Relative));
        deleted.IsSuccessStatusCode.ShouldBeTrue(await deleted.Content.ReadAsStringAsync());
        await WaitForAuditAsync(SecurityAction.GroupDeleted, groupId);
    }

    // Waits until the background writer is idle for this test's records, then counts them.
    private async Task<int> CountAsync(SecurityAction action, string text)
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var payloads = await db.AuditRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.Source == "Identity" && a.OccurredAtUtc > DateTime.UtcNow.AddMinutes(-30))
            .Select(a => a.PayloadJson)
            .ToListAsync();
        return payloads.Count(p => p != null
            && p.Contains($"\"{action}\"", StringComparison.Ordinal)
            && p.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    // Audit records are written in the background: poll the audit store for the event about this role or group, and
    // answer its payload.
    private async Task<string> WaitForAuditAsync(SecurityAction action, string subjectId)
    {
        var reasonCode = action.ToString();
        for (var attempt = 0; attempt < 75; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            var payloads = await db.AuditRecords.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.Source == "Identity" && a.OccurredAtUtc > DateTime.UtcNow.AddMinutes(-30))
                .Select(a => a.PayloadJson)
                .ToListAsync();
            var match = payloads.FirstOrDefault(p => p != null
                && p.Contains($"\"{reasonCode}\"", StringComparison.Ordinal)
                && p.Contains(subjectId, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(200);
        }

        throw new ShouldAssertException($"No audit record '{reasonCode}' for {subjectId}.");
    }
}
