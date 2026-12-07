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
        // Arrange â€” two invitations, then the same creation time (far in the future, so they are the newest two).
        using var adminClient = await _auth.CreateRootAdminClientAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var emails = new[] { $"order-a-{tag}@example.com", $"order-b-{tag}@example.com" };
        foreach (var email in emails)
        {
            var invite = await adminClient.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/invitations", new { email });
            invite.IsSuccessStatusCode.ShouldBeTrue();
        }

        // The first-inserted row gets the smaller Id, so Id-descending is always the opposite of insertion order:
        // without the Id tiebreaker the heap order would win and the test would fail.
        var smallerId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var largerId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var sameTime = new DateTime(2999, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        try
        {
            await WithRootTenantAsync(async db =>
            {
                var rows = await db.MembershipInvitations
                    .Where(i => emails.Contains(i.Email))
                    .OrderBy(i => i.CreatedOnUtc)
                    .Select(i => new { i.Id, i.Email })
                    .ToListAsync();
                rows.Count.ShouldBe(2);
                var firstId = rows.Single(r => r.Email == emails[0]).Id;
                var secondId = rows.Single(r => r.Email == emails[1]).Id;
                await db.MembershipInvitations.Where(i => i.Id == firstId)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.Id, smallerId).SetProperty(i => i.CreatedOnUtc, sameTime));
                await db.MembershipInvitations.Where(i => i.Id == secondId)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.Id, largerId).SetProperty(i => i.CreatedOnUtc, sameTime));
            });

            // Act — one row per page.
            var first = await GetPageAsync(adminClient, 1);
            var second = await GetPageAsync(adminClient, 2);

            // Assert — one row on each page, each invitation once, in Id-descending order.
            first.Items.Count.ShouldBe(1);
            second.Items.Count.ShouldBe(1);
            first.TotalCount.ShouldBeGreaterThanOrEqualTo(2);
            first.Items.Single().Id.ShouldBe(largerId);
            second.Items.Single().Id.ShouldBe(smallerId);
        }
        finally
        {
            await WithRootTenantAsync(db => db.MembershipInvitations
                .Where(i => i.Id == smallerId || i.Id == largerId || emails.Contains(i.Email))
                .ExecuteDeleteAsync());
        }
    }

    private async Task WithRootTenantAsync(Func<IdentityDbContext, Task> action)
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var store = sp.GetRequiredService<IMultiTenantStore<AppTenantInfo, string>>();
        var rootTenant = await store.GetAsync(MultitenancyConstants.Root.Id);
        rootTenant.ShouldNotBeNull();
        using var tenantUse = sp.GetRequiredService<ITenantAccessor>().Use(rootTenant);
        await action(sp.GetRequiredService<IdentityDbContext>());
    }

    private static async Task<PagedResponse<InvitationDto>> GetPageAsync(HttpClient client, int pageNumber)
    {
        var response = await client.GetAsync(
            $"{TestConstants.IdentityBasePath}/invitations?PageNumber={pageNumber}&PageSize=1");
        return await response.DeserializeAsync<PagedResponse<InvitationDto>>();
    }
}
