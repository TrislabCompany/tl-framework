using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Auditing.Persistence;
using Trislab.Modules.Identity.Data;

namespace Integration.Tests.Tests.Authentication;

/// <summary>
/// ADR-015 of tl-product-ideas: a user's own linked sign-ins. <c>GET /sso-links</c> lists them; <c>DELETE</c> removes one,
/// ends the sessions it signed in and blocks linking it again by e-mail; <c>POST</c> (the BFF, after the code flow)
/// links one while signed in, for the account's own verified address only, and lifts the block.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class SsoLinkTests
{
    private const string Identity = TestConstants.IdentityBasePath;
    private const string Links = $"{Identity}/sso-links";
    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public SsoLinkTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task List_Should_ShowTheProvider_AfterTheFirstSsoSignIn()
    {
        var user = await CreateRootUserAsync("link-list");
        using var client = await SsoClientAsync(NewSubject(), user.Email, TestConstants.RootTenantId);

        using var links = await ListAsync(client);

        var link = links.RootElement.GetProperty("links").EnumerateArray().ShouldHaveSingleItem();
        link.GetProperty("provider").GetString().ShouldBe(TestSsoProvider.Name);
        link.GetProperty("requiredByTenant").GetBoolean().ShouldBeFalse();
        links.RootElement.GetProperty("providers").EnumerateArray().Select(p => p.GetString()).ShouldContain(TestSsoProvider.Name);
    }

    [Fact]
    public async Task Remove_Should_EndItsSessions_BlockLinkingByEmail_AndBeAudited()
    {
        var user = await CreateRootUserAsync("link-remove");
        using var sso = await SsoClientAsync(NewSubject(), user.Email, TestConstants.RootTenantId);
        using var password = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password);

        using (var removed = await password.DeleteAsync($"{Links}/{TestSsoProvider.Name.ToUpperInvariant()}"))
        {
            removed.StatusCode.ShouldBe(HttpStatusCode.NoContent, await removed.Content.ReadAsStringAsync());
        }

        var active = await ActiveSessionMethodsAsync(user.UserId);
        active.ShouldContain("password");
        active.ShouldNotContain($"sso:{TestSsoProvider.Name}");
        using (var links = await ListAsync(password))
        {
            links.RootElement.GetProperty("links").GetArrayLength().ShouldBe(0);
        }

        // Another subject of the provider with the same verified address no longer links the account.
        using (var again = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), user.Email), TestConstants.RootTenantId))
        {
            await ShouldFailAsync(again, HttpStatusCode.Unauthorized, "Identity.SsoLinkRemoved");
        }

        (await WaitForAuditAsync(SecurityAction.SignInUnlinked, user.UserId)).ShouldContain("revokedSessions");
        using var twice = await password.DeleteAsync($"{Links}/{TestSsoProvider.Name}");
        twice.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Link_Should_LinkWhileSignedIn_AndLiftTheBlock()
    {
        var user = await CreateRootUserAsync("link-again");
        using (var sso = await SsoClientAsync(NewSubject(), user.Email, TestConstants.RootTenantId))
        {
            using var removed = await sso.DeleteAsync($"{Links}/{TestSsoProvider.Name}");
            removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var password = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password);
        var subject = NewSubject();
        using (var linked = await LinkAsync(password, TestSsoProvider.IdToken(subject, user.Email)))
        {
            linked.StatusCode.ShouldBe(HttpStatusCode.NoContent, await linked.Content.ReadAsStringAsync());
        }

        using (var links = await ListAsync(password))
        {
            links.RootElement.GetProperty("links").GetArrayLength().ShouldBe(1);
        }

        // The subject signs in now, and the block is gone: a new subject with the verified address links again.
        using (var bySubject = await SsoAsync(TestSsoProvider.IdToken(subject, email: null, emailVerified: false), TestConstants.RootTenantId))
        {
            bySubject.StatusCode.ShouldBe(HttpStatusCode.OK, await bySubject.Content.ReadAsStringAsync());
        }

        using (var byEmail = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), user.Email), TestConstants.RootTenantId))
        {
            byEmail.StatusCode.ShouldBe(HttpStatusCode.OK, await byEmail.Content.ReadAsStringAsync());
        }

        (await WaitForAuditAsync(SecurityAction.SignInLinked, user.UserId, "\"owner\"")).ShouldContain(TestSsoProvider.Name);
    }

    [Fact]
    public async Task Link_Should_Return403_When_TheProviderDidNotVerifyTheAccountsOwnAddress()
    {
        var user = await CreateRootUserAsync("link-email");
        using var password = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password);

        using (var other = await LinkAsync(password, TestSsoProvider.IdToken(NewSubject(), "someone-else@example.com")))
        {
            await ShouldFailAsync(other, HttpStatusCode.Forbidden, "Identity.SsoLinkEmailMismatch");
        }

        using (var unverified = await LinkAsync(password, TestSsoProvider.IdToken(NewSubject(), user.Email, emailVerified: false)))
        {
            await ShouldFailAsync(unverified, HttpStatusCode.Forbidden, "Identity.SsoLinkEmailMismatch");
        }

        using var links = await ListAsync(password);
        links.RootElement.GetProperty("links").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Link_Should_Return409_When_TheSubjectIsAnotherAccounts()
    {
        var holder = await CreateRootUserAsync("link-holder");
        var subject = NewSubject();
        (await SsoClientAsync(subject, holder.Email, TestConstants.RootTenantId)).Dispose();

        var user = await CreateRootUserAsync("link-taker");
        using var password = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password);
        using var taken = await LinkAsync(password, TestSsoProvider.IdToken(subject, user.Email));

        await ShouldFailAsync(taken, HttpStatusCode.Conflict, "Identity.SsoLinkedToAnotherAccount");
    }

    [Fact]
    public async Task Link_Should_Return401_When_TheTokenIsReplayed()
    {
        var user = await CreateRootUserAsync("link-replay");
        using var password = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password);
        var token = TestSsoProvider.IdToken(NewSubject(), user.Email);
        using (var first = await LinkAsync(password, token))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.NoContent, await first.Content.ReadAsStringAsync());
        }

        using var again = await LinkAsync(password, token);
        await ShouldFailAsync(again, HttpStatusCode.Unauthorized, "Identity.SsoFailed");
    }

    [Fact]
    public async Task LinkAndList_Should_Return401_When_NotSignedIn()
    {
        using var anonymous = _factory.CreateClient();
        using var list = await anonymous.GetAsync(Links);
        using var link = await LinkAsync(anonymous, TestSsoProvider.IdToken(NewSubject(), TestConstants.RootAdminEmail));
        using var remove = await anonymous.DeleteAsync($"{Links}/{TestSsoProvider.Name}");

        list.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        link.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        remove.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Remove_Should_Return409_When_ATenantOfTheUserRequiresTheProvider()
    {
        var tenant = await CreateTenantAsync("link-req");
        using var admin = await SsoClientAsync(NewSubject(), AdminEmail(tenant), tenant);
        await RequireDirectlyAsync(tenant, TestSsoProvider.Name);

        using (var refused = await admin.DeleteAsync($"{Links}/{TestSsoProvider.Name}"))
        {
            await ShouldFailAsync(refused, HttpStatusCode.Conflict, "Identity.SsoLinkRequiredByTenant");
        }

        using var links = await ListAsync(admin);
        links.RootElement.GetProperty("links")[0].GetProperty("requiredByTenant").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Sso_Should_LinkDespiteTheBlock_OnlyIntoTheMembersTenantThatRequiresIt()
    {
        var tenant = await CreateTenantAsync("link-own");
        var email = AdminEmail(tenant);
        using (var admin = await SsoClientAsync(NewSubject(), email, tenant))
        {
            using var removed = await admin.DeleteAsync($"{Links}/{TestSsoProvider.Name}");
            removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await RequireDirectlyAsync(tenant, TestSsoProvider.Name);

        // Without the tenant, or into one the account isn't a member of, the block holds.
        using (var noTenant = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), email), tenant: null))
        {
            await ShouldFailAsync(noTenant, HttpStatusCode.Unauthorized, "Identity.SsoLinkRemoved");
        }

        // The provider is the member's only way into their own tenant: the block gives way there.
        using var own = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), email), tenant);
        own.StatusCode.ShouldBe(HttpStatusCode.OK, await own.Content.ReadAsStringAsync());
    }

    private static string NewSubject() => $"sso-{Guid.NewGuid():N}";

    private static string AdminEmail(string tenantId) => $"admin-{tenantId}@tenant.com";

    private async Task<InvitedUser> CreateRootUserAsync(string prefix)
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        return await TestUsers.InviteAndAcceptAsync(_factory, root, prefix);
    }

    private static async Task<JsonDocument> ListAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Links);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body);
    }

    private static Task<HttpResponseMessage> LinkAsync(HttpClient client, string idToken) =>
        client.PostAsJsonAsync(Links, new { provider = TestSsoProvider.Name, idToken });

    /// <summary>Signs in by the test provider and returns a client with that session's access token.</summary>
    private async Task<HttpClient> SsoClientAsync(string subject, string email, string tenant)
    {
        using var response = await SsoAsync(TestSsoProvider.IdToken(subject, email), tenant);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var answer = JsonDocument.Parse(body);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", answer.RootElement.GetProperty("accessToken").GetString());
        client.DefaultRequestHeaders.Add("tenant", tenant);
        return client;
    }

    private async Task<HttpResponseMessage> SsoAsync(string idToken, string? tenant)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/sso")
        {
            Content = JsonContent.Create(new { provider = TestSsoProvider.Name, idToken }),
        };
        if (tenant is not null)
        {
            request.Headers.Add("tenant", tenant);
        }

        request.Headers.Add("X-Trislab-App", tenant == TestConstants.RootTenantId ? "admin" : "dashboard");
        return await client.SendAsync(request);
    }

    private async Task<List<string?>> ActiveSessionMethodsAsync(string userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.UserSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.UserId == userId && !s.IsRevoked)
            .Select(s => s.SignInMethod)
            .ToListAsync();
    }

    /// <summary>Requires a provider without the endpoint's checks, as a change made elsewhere would.</summary>
    private async Task RequireDirectlyAsync(string tenant, string provider)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var policy = Trislab.Modules.Identity.Domain.TenantSignInPolicy.Create(tenant);
        policy.Require(provider, "test", DateTime.UtcNow);
        db.TenantSignInPolicies.Add(policy);
        await db.SaveChangesAsync();
    }

    private async Task<string> CreateTenantAsync(string prefix)
    {
        var tenantId = $"{prefix}-{Guid.NewGuid().ToString("N")[..8]}";
        using var root = await _auth.CreateRootAdminClientAsync();
        using var response = await root.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = tenantId,
            name = $"Tenant {tenantId}",
            connectionString = (string?)null,
            adminEmail = AdminEmail(tenantId),
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{tenantId}.issuer",
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        await TenantProvisioningWait.WaitForProvisioningAsync(root, tenantId);
        return tenantId;
    }

    private async Task<string> WaitForAuditAsync(SecurityAction action, string userId, string? alsoContains = null)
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
                && p.Contains(userId, StringComparison.OrdinalIgnoreCase)
                && (alsoContains is null || p.Contains(alsoContains, StringComparison.Ordinal)));
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(200);
        }

        throw new ShouldAssertException($"no {reasonCode} audit record for {userId}");
    }

    private static async Task ShouldFailAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(status, body);
        using var problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("code").GetString().ShouldBe(code);
    }
}
