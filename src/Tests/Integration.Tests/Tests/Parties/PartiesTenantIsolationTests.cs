using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.Parties.Contracts.Dtos;

namespace Integration.Tests.Tests.Parties;

/// <summary>
/// Multi-tenant mode only: one tenant's parties are invisible to another tenant, on every route and through the
/// contract a module reads them by. Each foreign id answers 404, as an id that does not exist does.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class PartiesTenantIsolationTests
{
    private const string BasePath = "/api/v1/parties";
    private const string ProfilePath = "/api/v1/test/party-profiles";

    private readonly AuthHelper _auth;

    public PartiesTenantIsolationTests(TrislabWebApplicationFactory factory)
    {
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task Another_Tenant_Should_Not_See_Change_Or_Delete_The_Parties_Of_The_Root_Tenant()
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var name = $"Isolated {Guid.NewGuid():N}";
        var email = $"{Guid.NewGuid():N}@example.test";
        using var created = await rootClient.PostAsJsonAsync(BasePath, new { kind = "Person", name, email });
        var partyId = await created.DeserializeAsync<Guid>();

        using var otherClient = await CreateOtherTenantClientAsync();

        using var list = await otherClient.GetAsync($"{BasePath}?search={Uri.EscapeDataString(name)}");
        (await list.DeserializeAsync<PagedResponse<PartyDto>>()).Items.ShouldBeEmpty();
        using var byEmail = await otherClient.GetAsync($"{BasePath}?search={Uri.EscapeDataString(email)}");
        (await byEmail.DeserializeAsync<PagedResponse<PartyDto>>()).Items.ShouldBeEmpty();
        using var duplicates = await otherClient.GetAsync($"{BasePath}/duplicates?email={Uri.EscapeDataString(email)}");
        (await duplicates.DeserializeAsync<List<PartyDto>>()).ShouldBeEmpty();

        using var get = await otherClient.GetAsync($"{BasePath}/{partyId}");
        get.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await get.Content.ReadAsStringAsync()).ShouldNotContain(name);
        (await otherClient.PutAsJsonAsync($"{BasePath}/{partyId}", new { name = "Hijacked" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await otherClient.DeleteAsync($"{BasePath}/{partyId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await otherClient.PutAsJsonAsync($"{BasePath}/{partyId}/do-not-contact", new { doNotContact = true })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await otherClient.PutAsJsonAsync($"{BasePath}/{partyId}/user", new { userId = "x" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // A user that is not a member of this tenant (any other tenant's user) cannot be linked here.
        using var otherParty = await otherClient.PostAsJsonAsync(BasePath, new { kind = "Person", name = "Other party" });
        var otherPartyId = await otherParty.DeserializeAsync<Guid>();
        (await otherClient.PutAsJsonAsync($"{BasePath}/{otherPartyId}/user", new { userId = Guid.NewGuid().ToString() }))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // A module reading by PartyId through the contract sees nothing of another tenant either.
        (await otherClient.PutAsJsonAsync($"{ProfilePath}/{partyId}", new { nickname = "Stolen" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // The same e-mail is not a duplicate across tenants: the other tenant can register it.
        using var sameEmail = await otherClient.PostAsJsonAsync(BasePath, new { kind = "Person", name = "Same mail", email });
        sameEmail.StatusCode.ShouldBe(HttpStatusCode.OK, await sameEmail.Content.ReadAsStringAsync());

        // Nothing of it reached the root tenant's party.
        using var after = await rootClient.GetAsync($"{BasePath}/{partyId}");
        (await after.DeserializeAsync<PartyDto>()).Name.ShouldBe(name);
    }

    [Fact]
    public async Task A_Legal_Person_Of_Another_Tenant_Cannot_Be_Used_As_The_Employer_Of_A_Person()
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        using var org = await rootClient.PostAsJsonAsync(BasePath, new { kind = "Organization", name = $"Org {Guid.NewGuid():N}" });
        var orgId = await org.DeserializeAsync<Guid>();
        using var otherClient = await CreateOtherTenantClientAsync();

        using var response = await otherClient.PostAsJsonAsync(BasePath,
            new { kind = "Person", name = "Cross", organizationId = orgId });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<HttpClient> CreateOtherTenantClientAsync()
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var uniqueId = Guid.NewGuid().ToString("N")[..8];
        var tenantId = $"parties-{uniqueId}";
        var adminEmail = $"parties-admin-{uniqueId}@tenant.com";

        var response = await rootClient.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = tenantId,
            name = $"Tenant {tenantId}",
            connectionString = (string?)null,
            adminEmail,
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{tenantId}.issuer",
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        await TenantProvisioningWait.WaitForProvisioningAsync(rootClient, tenantId);

        for (int i = 0; i < 30; i++)
        {
            try
            {
                return await _auth.CreateAuthenticatedClientAsync(adminEmail, TestConstants.DefaultPassword, tenantId);
            }
            catch (HttpRequestException) when (i < 29)
            {
                await Task.Delay(1000);
            }
        }

        return await _auth.CreateAuthenticatedClientAsync(adminEmail, TestConstants.DefaultPassword, tenantId);
    }
}
