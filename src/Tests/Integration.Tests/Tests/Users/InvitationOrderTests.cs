using Finbuckle.MultiTenant.Abstractions;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.Identity.Contracts.DTOs;
using Trislab.Modules.Identity.Data;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Integration.Tests.Tests.Users;

/// <summary>
/// Pages of the invitation list never repeat or skip a row when invitations share one creation time:
/// the list is ordered by CreatedOnUtc, then by Id.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class InvitationOrderTests
{
    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public InvitationOrderTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task GetInvitations_Should_PageStably_When_CreationTimesAreEqual()
    {
        // Arrange — two invitations, then the same creation time (far in the future, so they are the newest two).
        using var adminClient = await _auth.CreateRootAdminClientAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var emails = new[] { $"order-a-{tag}@example.com", $"order-b-{tag}@example.com" };
        foreach (var email in emails)
        {
            var invite = await adminClient.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/invitations", new { email });
            invite.IsSuccessStatusCode.ShouldBeTrue();
        }

        var sameTime = new DateTime(2999, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        List<Guid> expectedOrder;
        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var store = sp.GetRequiredService<IMultiTenantStore<AppTenantInfo, string>>();
            var rootTenant = await store.GetAsync(MultitenancyConstants.Root.Id);
            rootTenant.ShouldNotBeNull();
            using var tenantUse = sp.GetRequiredService<ITenantAccessor>().Use(rootTenant);

            var db = sp.GetRequiredService<IdentityDbContext>();
            await db.MembershipInvitations
                .Where(i => emails.Contains(i.Email))
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.CreatedOnUtc, sameTime));
            expectedOrder = await db.MembershipInvitations
                .Where(i => emails.Contains(i.Email))
                .OrderByDescending(i => i.Id)
                .Select(i => i.Id)
                .ToListAsync();
        }

        // Act — one row per page.
        var first = await GetPageAsync(adminClient, 1);
        var second = await GetPageAsync(adminClient, 2);

        // Assert — each invitation exactly once, in Id-descending order.
        first.Items.Select(i => i.Id).Concat(second.Items.Select(i => i.Id))
            .Take(2).ShouldBe(expectedOrder);
        first.Items.Count.ShouldBe(1);
        second.Items.Count.ShouldBe(1);
    }

    private static async Task<PagedResponse<InvitationDto>> GetPageAsync(HttpClient client, int pageNumber)
    {
        var response = await client.GetAsync(
            $"{TestConstants.IdentityBasePath}/invitations?PageNumber={pageNumber}&PageSize=1");
        return await response.DeserializeAsync<PagedResponse<InvitationDto>>();
    }
}
