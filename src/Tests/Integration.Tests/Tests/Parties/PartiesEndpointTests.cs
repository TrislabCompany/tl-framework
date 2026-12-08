using System.Text.Json;
using System.Text.Json.Serialization;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.Dtos;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Integration.Tests.Tests.Sessions;

namespace Integration.Tests.Tests.Parties;

/// <summary>
/// The Parties module end to end, in both tenancy modes: the register, search and duplicate warnings, the legal
/// person and its people, do-not-contact, who may call it, and the profile a test module keeps keyed by PartyId.
/// </summary>
public abstract class PartiesEndpointTestsBase
{
    private const string BasePath = "/api/v1/parties";
    private const string ProfilePath = "/api/v1/test/party-profiles";

    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    protected PartiesEndpointTestsBase(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    // ─── who may call it ─────────────────────────────────────────────

    [Fact]
    public async Task Parties_Should_Return401_When_Unauthenticated()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("tenant", _factory.TenantId);

        using var response = await client.GetAsync(BasePath);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Parties_Should_Return403_For_A_Basic_User_On_Every_Operation()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var partyId = await CreatePersonAsync(admin, $"Hidden {Guid.NewGuid():N}");
        var invited = await TestUsers.InviteAndAcceptAsync(_factory, admin, "parties-basic", firstName: "parties-basic");
        using var basic = await _auth.CreateAuthenticatedClientAsync(invited.Email, invited.Password, _factory.TenantId);

        (await basic.GetAsync(BasePath)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.GetAsync($"{BasePath}/{partyId}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.GetAsync($"{BasePath}/duplicates?email=a@b.test")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.GetAsync($"{BasePath}/settings")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Person, "Nope"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.PutAsJsonAsync($"{BasePath}/{partyId}", PartyBody(PartyKind.Person, "Nope"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.DeleteAsync($"{BasePath}/{partyId}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.PutAsJsonAsync($"{BasePath}/{partyId}/do-not-contact", new { doNotContact = true })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.PutAsJsonAsync($"{BasePath}/{partyId}/marketing", new { marketingStatus = "OptedIn" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await basic.PutAsJsonAsync($"{BasePath}/{partyId}/user", new { userId = "u" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Nothing the basic user tried changed the party.
        (await GetAsync(admin, partyId)).DoNotContact.ShouldBeFalse();
    }

    // ─── the register ────────────────────────────────────────────────

    [Fact]
    public async Task Party_Should_Be_Created_Read_Updated_And_Deleted()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var name = $"Ana {Guid.NewGuid():N}";

        var id = await CreatePersonAsync(client, name, email: $"{Guid.NewGuid():N}@example.test");

        var party = await GetAsync(client, id);
        party.Name.ShouldBe(name);
        party.Kind.ShouldBe(PartyKind.Person);
        party.CountryCode.ShouldBe("SI");

        using var update = await client.PutAsJsonAsync($"{BasePath}/{id}", PartyBody(PartyKind.Person, $"{name} B", party.Email));
        update.StatusCode.ShouldBe(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());
        (await GetAsync(client, id)).Name.ShouldBe($"{name} B");

        using var delete = await client.DeleteAsync($"{BasePath}/{id}");
        delete.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync($"{BasePath}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ListAsync(client, $"search={Uri.EscapeDataString(name)}")).Items.ShouldBeEmpty();
        (await client.PutAsJsonAsync($"{BasePath}/{id}", PartyBody(PartyKind.Person, "x"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_Should_Return400_For_A_Missing_Name_A_Bad_Email_Or_A_Bad_Country()
    {
        using var client = await _auth.CreateRootAdminClientAsync();

        (await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Person, ""))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Person, "X", email: "not-an-email"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Person, "X", countryCode: "SVN"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Settings_Should_Report_What_The_Product_Switched_On()
    {
        using var client = await _auth.CreateRootAdminClientAsync();

        var settings = await (await client.GetAsync($"{BasePath}/settings")).DeserializeAsync<PartiesSettingsDto>();

        settings.AllowPersons.ShouldBeTrue();
        settings.AllowOrganizations.ShouldBeTrue();
        settings.MarketingFieldsEnabled.ShouldBeFalse();
    }

    // ─── search and duplicates ───────────────────────────────────────

    [Fact]
    public async Task Search_Should_Match_Part_Of_A_Name_An_Email_Or_The_Legal_Person()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var token = Guid.NewGuid().ToString("N")[..10];
        var orgId = await CreateOrganizationAsync(client, $"Firm{token} Ltd");
        var personId = await CreatePersonAsync(client, $"Person {Guid.NewGuid():N}", organizationId: orgId);
        var byName = await CreatePersonAsync(client, $"Zed{token}", email: $"{Guid.NewGuid():N}@example.test");
        var byEmail = await CreatePersonAsync(client, $"Other {Guid.NewGuid():N}", email: $"mail{token}@example.test");

        var found = (await ListAsync(client, $"search={token}")).Items.Select(p => p.Id).ToList();
        found.ShouldContain(orgId);
        found.ShouldContain(personId, "a person is found through the name of the legal person");
        found.ShouldContain(byName);
        found.ShouldContain(byEmail);

        (await ListAsync(client, $"search={token.ToUpperInvariant()}")).Items.Count.ShouldBe(found.Count, "case is ignored");
        (await ListAsync(client, $"search={token}&kind=Organization")).Items.Select(p => p.Id).ShouldBe([orgId]);
        var people = (await ListAsync(client, $"organizationId={orgId}")).Items;
        people.Select(p => p.Id).ShouldBe([personId]);
        people.Single().OrganizationName.ShouldBe($"Firm{token} Ltd");
    }

    [Fact]
    public async Task Search_Should_Treat_Wildcards_As_Text()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        await CreatePersonAsync(client, $"Plain {Guid.NewGuid():N}");

        (await ListAsync(client, "search=%25")).Items.ShouldBeEmpty();
        (await ListAsync(client, "search=_")).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task List_Should_Page_And_Return400_For_A_Page_Size_Over_The_Limit()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var token = Guid.NewGuid().ToString("N")[..10];
        for (var i = 0; i < 3; i++)
        {
            await CreatePersonAsync(client, $"Page{token}{i}");
        }

        var page = await ListAsync(client, $"search=Page{token}&pageNumber=2&pageSize=2");

        page.TotalCount.ShouldBe(3);
        page.TotalPages.ShouldBe(2);
        page.Items.Count.ShouldBe(1);
        (await client.GetAsync($"{BasePath}?pageSize=101")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_Should_Warn_With_409_And_The_Existing_Party_When_The_Email_Or_Tax_Number_Exists()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var email = $"{Guid.NewGuid():N}@example.test";
        var tax = $"SI{Guid.NewGuid().GetHashCode() & 0x7FFFFFFF}";
        var existing = await CreatePersonAsync(client, $"First {Guid.NewGuid():N}", email: email, taxNumber: tax);

        using var sameEmail = await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Person, "Second", email: email.ToUpperInvariant()));
        sameEmail.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await sameEmail.Content.ReadAsStringAsync()).ShouldContain(existing.ToString());

        using var sameTax = await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Organization, "Third", taxNumber: tax.Insert(2, " ")));
        sameTax.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var duplicates = await (await client.GetAsync($"{BasePath}/duplicates?email={Uri.EscapeDataString(email)}")).DeserializeAsync<List<PartyDto>>();
        duplicates.Select(d => d.Id).ShouldBe([existing]);
        (await (await client.GetAsync($"{BasePath}/duplicates?email={Uri.EscapeDataString(email)}&excludePartyId={existing}")).DeserializeAsync<List<PartyDto>>())
            .ShouldBeEmpty();

        // The user chose to add it anyway.
        using var forced = await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Person, "Second", email: email, allowDuplicate: true));
        forced.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Update_Should_Warn_When_It_Takes_The_Email_Of_Another_Party_But_Not_Its_Own()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var emailA = $"{Guid.NewGuid():N}@example.test";
        var a = await CreatePersonAsync(client, $"A {Guid.NewGuid():N}", email: emailA);
        var b = await CreatePersonAsync(client, $"B {Guid.NewGuid():N}", email: $"{Guid.NewGuid():N}@example.test");

        (await client.PutAsJsonAsync($"{BasePath}/{a}", PartyBody(PartyKind.Person, "A renamed", email: emailA))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PutAsJsonAsync($"{BasePath}/{b}", PartyBody(PartyKind.Person, "B", email: emailA))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    // ─── legal persons and their people ──────────────────────────────

    [Fact]
    public async Task A_Legal_Person_Cannot_Belong_To_One_And_A_Person_Needs_An_Existing_One()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var orgId = await CreateOrganizationAsync(client, $"Org {Guid.NewGuid():N}");
        var personId = await CreatePersonAsync(client, $"Person {Guid.NewGuid():N}");

        (await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Organization, $"Sub {Guid.NewGuid():N}", organizationId: orgId)))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Person, $"X {Guid.NewGuid():N}", organizationId: Guid.NewGuid())))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        // A natural person is not a legal person.
        (await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Person, $"Y {Guid.NewGuid():N}", organizationId: personId)))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PutAsJsonAsync($"{BasePath}/{orgId}", PartyBody(PartyKind.Organization, "Org", organizationId: orgId)))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Deleting_A_Legal_Person_Detaches_Its_People_And_Keeps_Them()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var orgId = await CreateOrganizationAsync(client, $"Org {Guid.NewGuid():N}");
        var personId = await CreatePersonAsync(client, $"Person {Guid.NewGuid():N}", organizationId: orgId);

        (await client.DeleteAsync($"{BasePath}/{orgId}")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var person = await GetAsync(client, personId);
        person.OrganizationId.ShouldBeNull();
        person.OrganizationName.ShouldBeNull();
    }

    // ─── contact preferences ─────────────────────────────────────────

    [Fact]
    public async Task DoNotContact_Should_Be_Set_With_A_Reason_And_A_Date_Exposed_To_Modules_And_Cleared()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var id = await CreatePersonAsync(client, $"Quiet {Guid.NewGuid():N}");

        using var set = await client.PutAsJsonAsync($"{BasePath}/{id}/do-not-contact", new { doNotContact = true, reason = "asked by phone" });
        set.StatusCode.ShouldBe(HttpStatusCode.OK);
        var party = await GetAsync(client, id);
        party.DoNotContact.ShouldBeTrue();
        party.DoNotContactReason.ShouldBe("asked by phone");
        party.DoNotContactOnUtc.ShouldNotBeNull();

        (await client.PutAsJsonAsync($"{ProfilePath}/{id}", new { nickname = "Quiet" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReadProfileAsync(client, id)).GetProperty("doNotContact").GetBoolean()
            .ShouldBeTrue("IPartyReader exposes it to every module that mails people");

        using var clear = await client.PutAsJsonAsync($"{BasePath}/{id}/do-not-contact", new { doNotContact = false });
        clear.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cleared = await GetAsync(client, id);
        cleared.DoNotContact.ShouldBeFalse();
        cleared.DoNotContactReason.ShouldBeNull();
        (await ReadProfileAsync(client, id)).GetProperty("doNotContact").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Marketing_Fields_Should_Be_Refused_With_422_Until_The_Product_Switches_Them_On()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var id = await CreatePersonAsync(client, $"Lead {Guid.NewGuid():N}");

        using var response = await client.PutAsJsonAsync($"{BasePath}/{id}/marketing",
            new { source = "web", legalBasisNote = "consent", marketingStatus = "OptedIn" });

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await GetAsync(client, id)).MarketingStatus.ShouldBe(MarketingStatus.Unknown);
    }

    [Fact]
    public async Task A_Party_Can_Be_Linked_To_A_Member_Of_The_Tenant_And_Unlinked()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var id = await CreatePersonAsync(client, $"Member {Guid.NewGuid():N}");
        var user = await TestUsers.InviteAndAcceptAsync(_factory, client, "party-link", firstName: "party-link");

        (await client.PutAsJsonAsync($"{BasePath}/{id}/user", new { userId = user.UserId })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(client, id)).UserId.ShouldBe(user.UserId);

        (await client.PutAsJsonAsync($"{BasePath}/{id}/user", new { userId = (string?)null })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(client, id)).UserId.ShouldBeNull();
    }

    [Fact]
    public async Task A_User_Can_Be_Linked_To_One_Live_Party_Only_And_Is_Free_Again_When_That_Party_Is_Deleted()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var first = await CreatePersonAsync(client, $"First {Guid.NewGuid():N}");
        var second = await CreatePersonAsync(client, $"Second {Guid.NewGuid():N}");
        var user = await TestUsers.InviteAndAcceptAsync(_factory, client, "party-one", firstName: "party-one");
        (await client.PutAsJsonAsync($"{BasePath}/{first}/user", new { userId = user.UserId })).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var again = await client.PutAsJsonAsync($"{BasePath}/{second}/user", new { userId = user.UserId });
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GetAsync(client, second)).UserId.ShouldBeNull();
        // The same party may be linked again to the same user.
        (await client.PutAsJsonAsync($"{BasePath}/{first}/user", new { userId = user.UserId })).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.DeleteAsync($"{BasePath}/{first}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PutAsJsonAsync($"{BasePath}/{second}/user", new { userId = user.UserId })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Linking_An_Unknown_User_Is_Refused_With_422()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var id = await CreatePersonAsync(client, $"Nobody {Guid.NewGuid():N}");

        using var response = await client.PutAsJsonAsync($"{BasePath}/{id}/user", new { userId = Guid.NewGuid().ToString() });

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await GetAsync(client, id)).UserId.ShouldBeNull();
    }

    // ─── a module's own profile, keyed by PartyId ────────────────────

    [Fact]
    public async Task A_Module_Can_Add_Its_Own_Profile_Keyed_By_PartyId_And_Read_The_Party_Through_Contracts()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var name = $"Profiled {Guid.NewGuid():N}";
        var id = await CreatePersonAsync(client, name);

        (await client.PutAsJsonAsync($"{ProfilePath}/{id}", new { nickname = "Anny" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.PutAsJsonAsync($"{ProfilePath}/{id}", new { nickname = "Ann" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var read = await client.GetAsync($"{ProfilePath}/{id}");
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = JsonElement.Parse(await read.Content.ReadAsStringAsync());
        body.GetProperty("partyId").GetGuid().ShouldBe(id);
        body.GetProperty("nickname").GetString().ShouldBe("Ann");
        body.GetProperty("partyName").GetString().ShouldBe(name);

        (await client.PutAsJsonAsync($"{ProfilePath}/{Guid.NewGuid()}", new { nickname = "Ghost" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deleting_A_Party_Should_Remove_The_Profiles_Of_The_Modules_Through_PartyDeleted()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var id = await CreatePersonAsync(client, $"Gone {Guid.NewGuid():N}");
        (await client.PutAsJsonAsync($"{ProfilePath}/{id}", new { nickname = "Gone" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.DeleteAsync($"{BasePath}/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await OutboxDrain.DrainAsync(_factory.Services);

        // The profile handler ran: the profile is gone (and the party is anyway).
        (await client.GetAsync($"{ProfilePath}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ─── helpers ─────────────────────────────────────────────────────

    private static async Task<JsonElement> ReadProfileAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"{ProfilePath}/{id}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return JsonElement.Parse(await response.Content.ReadAsStringAsync());
    }

    protected static object PartyBody(
        PartyKind kind, string name, string? email = null, string? taxNumber = null, string countryCode = "SI",
        Guid? organizationId = null, bool allowDuplicate = false)
        => new
        {
            kind = kind.ToString(),
            name,
            email,
            phone = "+386 1 000 000",
            taxNumber,
            addressLine = "Main street 1",
            postalCode = "1000",
            city = "Ljubljana",
            countryCode,
            language = "sl-SI",
            organizationId,
            allowDuplicate,
        };

    protected static async Task<Guid> CreatePersonAsync(
        HttpClient client, string name, string? email = null, string? taxNumber = null, Guid? organizationId = null)
    {
        using var response = await client.PostAsJsonAsync(BasePath,
            PartyBody(PartyKind.Person, name, email, taxNumber, organizationId: organizationId));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<Guid>();
    }

    protected static async Task<Guid> CreateOrganizationAsync(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync(BasePath, PartyBody(PartyKind.Organization, name));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<Guid>();
    }

    protected static async Task<PartyDto> GetAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"{BasePath}/{id}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.DeserializeAsync<PartyDto>();
    }

    protected static async Task<PagedResponse<PartyDto>> ListAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync($"{BasePath}?{query}");
        return await response.DeserializeAsync<PagedResponse<PartyDto>>();
    }
}

[Collection(TrislabCollectionDefinition.Name)]
public sealed class PartiesEndpointTests(TrislabWebApplicationFactory factory) : PartiesEndpointTestsBase(factory);

[Collection(SingleTenantCollectionDefinition.Name)]
public sealed class PartiesEndpointTestsInSingleTenantMode(SingleTenantWebApplicationFactory factory)
    : PartiesEndpointTestsBase(factory);
