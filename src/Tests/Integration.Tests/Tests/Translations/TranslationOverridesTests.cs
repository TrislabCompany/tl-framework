using System.Text.Json;
using Trislab.Modules.Translations.Contracts.v1;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;

namespace Integration.Tests.Tests.Translations;

/// <summary>
/// The Translations module end to end: the anonymous read of one language and namespace with its ETag
/// and browser caching, the root-only writes, the cache cleared by a write, and an override reaching
/// the back end's own messages. Each test works in a namespace of its own, so the tests share the
/// database without seeing each other's overrides.
/// </summary>
public abstract class TranslationOverridesTestsBase
{
    private const string BasePath = "/api/v1/translations/overrides";

    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    protected TranslationOverridesTestsBase(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    private static string NewNamespace() => $"test.{Guid.NewGuid():N}";

    // ─── anonymous read ──────────────────────────────────────────────

    [Fact]
    public async Task Get_Should_Answer_Anonymously_Without_A_Tenant_With_An_ETag_And_The_Content_Language()
    {
        using var anonymous = _factory.CreateClient();

        using var response = await anonymous.GetAsync($"{BasePath}?lng=sl-SI&ns={NewNamespace()}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentLanguage.ShouldBe(["sl-SI"]);
        (await response.DeserializeAsync<Dictionary<string, string>>()).ShouldBeEmpty();
        response.Headers.ETag.ShouldNotBeNull();
        response.Headers.ETag.IsWeak.ShouldBeFalse();
        response.Headers.CacheControl!.NoCache.ShouldBeTrue();
    }

    [Fact]
    public async Task Get_Should_Answer_304_When_The_ETag_Still_Matches()
    {
        using var anonymous = _factory.CreateClient();
        var url = $"{BasePath}?lng=en-US&ns={NewNamespace()}";
        using var first = await anonymous.GetAsync(url);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var second = await anonymous.SendAsync(request);

        second.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        second.Headers.ETag.ShouldBe(first.Headers.ETag);
        (await second.Content.ReadAsByteArrayAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("de-DE", "common")]   // a language the product doesn't offer
    [InlineData("sl", "common")]      // a neutral tag
    [InlineData("sl-SI", "1common")]  // a namespace that doesn't start with a letter
    [InlineData("sl-SI", "a/b")]      // a character a namespace can't hold
    public async Task Get_Should_Return400_For_A_Language_Or_Namespace_It_Does_Not_Accept(string lng, string ns)
    {
        using var anonymous = _factory.CreateClient();

        using var response = await anonymous.GetAsync($"{BasePath}?lng={lng}&ns={Uri.EscapeDataString(ns)}");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    // ─── root-only writes ────────────────────────────────────────────

    [Fact]
    public async Task Writes_Should_Return401_When_Unauthenticated()
    {
        using var anonymous = _factory.CreateClient();
        anonymous.DefaultRequestHeaders.Add("tenant", _factory.TenantId);

        using var put = await anonymous.PutAsJsonAsync(BasePath, new { culture = "sl-SI", @namespace = NewNamespace(), key = "k", value = "v" });
        using var list = await anonymous.GetAsync($"{BasePath}/all");
        using var delete = await anonymous.DeleteAsync($"{BasePath}/{Guid.NewGuid()}");

        put.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        list.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        delete.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Writes_Should_Return403_For_A_User_Without_The_Permissions()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var user = await TestUsers.InviteAndAcceptAsync(_factory, root, "translations");
        using var client = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password, _factory.TenantId);

        using var put = await client.PutAsJsonAsync(BasePath, new { culture = "sl-SI", @namespace = NewNamespace(), key = "k", value = "v" });
        using var list = await client.GetAsync($"{BasePath}/all");
        using var delete = await client.DeleteAsync($"{BasePath}/{Guid.NewGuid()}");

        put.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        delete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Set_Should_Reach_The_Anonymous_Read_At_Once_With_A_New_ETag_And_Delete_Should_Remove_It()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        using var anonymous = _factory.CreateClient();
        var ns = NewNamespace();
        var url = $"{BasePath}?lng=sl-SI&ns={ns}";
        using var before = await anonymous.GetAsync(url);

        using var set = await root.PutAsJsonAsync(BasePath, new { culture = "sl-SI", @namespace = ns, key = "title", value = "Naslov" });
        set.StatusCode.ShouldBe(HttpStatusCode.OK, await set.Content.ReadAsStringAsync());
        var created = await set.DeserializeAsync<TranslationOverrideDto>();

        // The write cleared the cache: the old ETag no longer matches, and the body carries the override.
        using var revalidate = new HttpRequestMessage(HttpMethod.Get, url);
        revalidate.Headers.IfNoneMatch.Add(before.Headers.ETag!);
        using var after = await anonymous.SendAsync(revalidate);
        after.StatusCode.ShouldBe(HttpStatusCode.OK);
        after.Headers.ETag.ShouldNotBe(before.Headers.ETag);
        (await after.DeserializeAsync<Dictionary<string, string>>()).ShouldBe(new Dictionary<string, string> { ["title"] = "Naslov" });

        // A second set of the same key replaces it rather than adding a row.
        using var replace = await root.PutAsJsonAsync(BasePath, new { culture = "sl-SI", @namespace = ns, key = "title", value = "Nov naslov" });
        (await replace.DeserializeAsync<TranslationOverrideDto>()).Id.ShouldBe(created.Id);
        using var listed = await root.GetAsync($"{BasePath}/all?lng=sl-SI&ns={ns}");
        (await listed.DeserializeAsync<List<TranslationOverrideDto>>()).ShouldHaveSingleItem().Value.ShouldBe("Nov naslov");

        // Another language of the same namespace is untouched.
        using var english = await anonymous.GetAsync($"{BasePath}?lng=en-US&ns={ns}");
        (await english.DeserializeAsync<Dictionary<string, string>>()).ShouldBeEmpty();

        using var delete = await root.DeleteAsync($"{BasePath}/{created.Id}");
        delete.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var gone = await anonymous.GetAsync(url);
        (await gone.DeserializeAsync<Dictionary<string, string>>()).ShouldBeEmpty();
        gone.Headers.ETag.ShouldBe(before.Headers.ETag);
    }

    [Fact]
    public async Task Set_Should_Return400_For_An_Empty_Key_Or_Text_Or_A_Backend_Text_That_Does_Not_Format()
    {
        using var root = await _auth.CreateRootAdminClientAsync();

        using var noKey = await root.PutAsJsonAsync(BasePath, new { culture = "sl-SI", @namespace = NewNamespace(), key = "", value = "v" });
        using var noValue = await root.PutAsJsonAsync(BasePath, new { culture = "sl-SI", @namespace = NewNamespace(), key = "k", value = "" });

        // A back-end catalog's text must format: a stray brace would break every message of that key.
        using var badBrace = await root.PutAsJsonAsync(BasePath, new { culture = "sl-SI", @namespace = "TranslationsResources", key = "Translations.KeyRequired", value = "Ključ {" });
        // A front-end namespace takes i18next's {{name}}, not .NET's format, so any braces pass there.
        using var frontEnd = await root.PutAsJsonAsync(BasePath, new { culture = "sl-SI", @namespace = NewNamespace(), key = "k", value = "Živjo {{name}" });

        noKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        noValue.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        badBrace.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        frontEnd.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ─── the back end's own messages ─────────────────────────────────

    [Fact]
    public async Task An_Override_Of_A_Backend_Catalog_Key_Should_Change_The_Message_In_That_Language_Only()
    {
        using var root = await _auth.CreateRootAdminClientAsync();

        using var set = await root.PutAsJsonAsync(BasePath, new
        {
            culture = "sl-SI",
            @namespace = "TranslationsResources",
            key = "Translations.KeyRequired",
            value = "Brez ključa ne gre.",
        });
        set.StatusCode.ShouldBe(HttpStatusCode.OK, await set.Content.ReadAsStringAsync());
        var created = await set.DeserializeAsync<TranslationOverrideDto>();

        try
        {
            (await KeyRequiredMessageAsync(root, "sl-SI")).ShouldBe("Brez ključa ne gre.");
            (await KeyRequiredMessageAsync(root, "en-US")).ShouldBe("The key is required.");
        }
        finally
        {
            using var cleanup = await root.DeleteAsync($"{BasePath}/{created.Id}");
            cleanup.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        // Removed: the catalog file's text again, at once.
        (await KeyRequiredMessageAsync(root, "sl-SI")).ShouldBe("Ključ je obvezen.");
    }

    /// <summary>
    /// The validation message of a set without a key, in one language. A validation message is resolved
    /// inside the request, under its negotiated culture, with the overrides loaded.
    /// </summary>
    private static async Task<string> KeyRequiredMessageAsync(HttpClient client, string language)
    {
        // ?culture= first: it outranks the user's locale claim and Accept-Language.
        using var response = await client.PutAsJsonAsync(
            $"{BasePath}?culture={language}", new { culture = "sl-SI", @namespace = NewNamespace(), key = "", value = "v" });
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return problem.RootElement.GetProperty("errors").GetProperty("Key")[0].GetString()!;
    }
}

[Collection(TrislabCollectionDefinition.Name)]
public sealed class TranslationOverridesTests(TrislabWebApplicationFactory factory) : TranslationOverridesTestsBase(factory)
{
    private readonly AuthHelper _auth = new(factory);

    /// <summary>
    /// A tenant's Admin holds the module's permissions, like every Admin permission, but the overrides
    /// belong to the whole product: in a multi-tenant product only the root tenant may see or change them.
    /// </summary>
    [Fact]
    public async Task A_Tenant_Admin_Should_Get_403_Although_They_Hold_The_Permissions()
    {
        var tenantId = await CreateTenantAsync();
        using var tenantAdmin = await _auth.CreateAuthenticatedClientAsync(
            $"admin-{tenantId}@tenant.com", TestConstants.DefaultPassword, tenantId);

        using var put = await tenantAdmin.PutAsJsonAsync(
            "/api/v1/translations/overrides", new { culture = "sl-SI", @namespace = "common", key = "k", value = "v" });
        using var list = await tenantAdmin.GetAsync("/api/v1/translations/overrides/all");
        using var delete = await tenantAdmin.DeleteAsync($"/api/v1/translations/overrides/{Guid.NewGuid()}");

        put.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        delete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<string> CreateTenantAsync()
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var tenantId = $"tr-{Guid.NewGuid().ToString("N")[..8]}";
        using var response = await rootClient.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = tenantId,
            name = $"Tenant {tenantId}",
            connectionString = (string?)null,
            adminEmail = $"admin-{tenantId}@tenant.com",
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{tenantId}.issuer",
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        await TenantProvisioningWait.WaitForProvisioningAsync(rootClient, tenantId);
        return tenantId;
    }
}

[Collection(SingleTenantCollectionDefinition.Name)]
public sealed class TranslationOverridesTestsInSingleTenantMode(SingleTenantWebApplicationFactory factory) : TranslationOverridesTestsBase(factory);
