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
/// ADR-015 of tl-product-ideas: a tenant can require single sign-on. Then a password opens it no more (sign-in, tenant
/// choice, refresh), and a new member accepts the invitation with the provider's sign-in instead of a password. Only a
/// session signed in by the provider can require it, so an administrator never locks the tenant against themselves.
/// Each test has tenants of its own: requiring SSO in the shared root tenant would close it to every other test.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class SsoTenantPolicyTests
{
    private const string Identity = TestConstants.IdentityBasePath;
    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public SsoTenantPolicyTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task Policy_Should_Return409_When_ThePasswordSessionRequiresAProvider()
    {
        var tenant = await CreateTenantAsync("sso-pw");
        using var admin = await _auth.CreateAuthenticatedClientAsync(AdminEmail(tenant), TestConstants.DefaultPassword, tenant);

        using var response = await admin.PutAsJsonAsync($"{Identity}/sign-in-policy", new { requiredSsoProvider = TestSsoProvider.Name });

        await ShouldFailAsync(response, HttpStatusCode.Conflict, "Identity.SsoPolicyNeedsSsoSession");
        await ShouldSignInWithPasswordAsync(tenant);
    }

    [Fact]
    public async Task Policy_Should_Return400_When_TheProviderIsUnknown()
    {
        var tenant = await CreateTenantAsync("sso-unknown");
        using var admin = await SsoClientAsync(AdminEmail(tenant), tenant);

        using var response = await admin.PutAsJsonAsync($"{Identity}/sign-in-policy", new { requiredSsoProvider = "nobody" });

        await ShouldFailAsync(response, HttpStatusCode.BadRequest, "Identity.SsoProviderUnknown");
    }

    [Fact]
    public async Task Policy_Should_ClosePasswordSignIn_AndEndPasswordSessions_UntilItIsLifted()
    {
        var tenant = await CreateTenantAsync("sso-req");
        var adminEmail = AdminEmail(tenant);
        var passwordSession = await PasswordSignInAsync(adminEmail, tenant);
        using var admin = await SsoClientAsync(adminEmail, tenant);

        using (var set = await admin.PutAsJsonAsync($"{Identity}/sign-in-policy", new { requiredSsoProvider = TestSsoProvider.Name.ToUpperInvariant() }))
        {
            set.StatusCode.ShouldBe(HttpStatusCode.OK, await set.Content.ReadAsStringAsync());
        }

        using (var policy = JsonDocument.Parse(await admin.GetStringAsync($"{Identity}/sign-in-policy")))
        {
            policy.RootElement.GetProperty("requiredSsoProvider").GetString().ShouldBe(TestSsoProvider.Name);
            policy.RootElement.GetProperty("providers").EnumerateArray().Select(p => p.GetString()).ShouldContain(TestSsoProvider.Name);
        }

        // A password opens the tenant no more, and says which provider does.
        using (var password = await IssueAsync(adminEmail, tenant))
        {
            await ShouldFailAsync(password, HttpStatusCode.Forbidden, "Identity.SsoRequired");
        }

        // The session that signed in with the password ended; the provider's still works.
        using (var refresh = await RefreshAsync(passwordSession))
        {
            refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, await refresh.Content.ReadAsStringAsync());
        }

        (await admin.GetAsync($"{Identity}/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await WaitForAuditAsync(SecurityAction.SignInPolicyChanged, tenant);

        using (var lift = await admin.PutAsJsonAsync($"{Identity}/sign-in-policy", new { requiredSsoProvider = (string?)null }))
        {
            lift.StatusCode.ShouldBe(HttpStatusCode.OK, await lift.Content.ReadAsStringAsync());
        }

        await ShouldSignInWithPasswordAsync(tenant);
    }

    [Fact]
    public async Task Policy_Should_EndASessionAtItsRefresh_When_ItWasNotRevoked()
    {
        // A session the policy did not revoke (set straight in the database, as by a change elsewhere) still ends at
        // its next refresh: every refresh checks the policy.
        var tenant = await CreateTenantAsync("sso-refresh");
        var session = await PasswordSignInAsync(AdminEmail(tenant), tenant);
        await RequireDirectlyAsync(tenant, TestSsoProvider.Name);

        using var refresh = await RefreshAsync(session);

        await ShouldFailAsync(refresh, HttpStatusCode.Forbidden, "Identity.SsoRequired");
    }

    [Fact]
    public async Task SignIn_Should_LeaveOutTheTenantsThatRequireSso_When_ThePasswordOpensAnother()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var open = await CreateTenantAsync($"sso-open-{unique}");
        var closed = await CreateTenantAsync($"sso-closed-{unique}");
        using var openAdmin = await _auth.CreateAuthenticatedClientAsync(AdminEmail(open), TestConstants.DefaultPassword, open);
        var user = await TestUsers.InviteAndAcceptAsync(_factory, openAdmin, "sso-both");

        // The closed tenant invites the same account, which accepts while signed in.
        using var closedAdmin = await _auth.CreateAuthenticatedClientAsync(AdminEmail(closed), TestConstants.DefaultPassword, closed);
        var before = await TestUsers.InvitationCountAsync(user.Email);
        await TestUsers.InviteAsync(closedAdmin, user.Email);
        var token = await TestUsers.WaitForInvitationTokenAsync(user.Email, before);
        using (var owner = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password, open))
        using (var accept = await owner.PostAsJsonAsync($"{Identity}/invitations/accept", new { token }))
        {
            accept.StatusCode.ShouldBe(HttpStatusCode.OK, await accept.Content.ReadAsStringAsync());
        }

        await RequireDirectlyAsync(closed, TestSsoProvider.Name);

        // Without a tenant, the password opens the only tenant it may: no list to choose from.
        using (var any = await IssueAsync(user.Email, tenant: null, password: user.Password))
        {
            var body = await any.Content.ReadAsStringAsync();
            any.StatusCode.ShouldBe(HttpStatusCode.OK, body);
            using var answer = JsonDocument.Parse(body);
            answer.RootElement.GetProperty("tenant").GetString().ShouldBe(open);
        }

        using var asked = await IssueAsync(user.Email, closed, user.Password);
        await ShouldFailAsync(asked, HttpStatusCode.Forbidden, "Identity.SsoRequired");
    }

    [Fact]
    public async Task Invitation_Should_BeAcceptedBySso_When_TheTenantRequiresIt()
    {
        var tenant = await CreateTenantAsync("sso-inv");
        using var admin = await SsoClientAsync(AdminEmail(tenant), tenant);
        (await admin.PutAsJsonAsync($"{Identity}/sign-in-policy", new { requiredSsoProvider = TestSsoProvider.Name })).EnsureSuccessStatusCode();

        var email = $"sso-new-{Guid.NewGuid().ToString("N")[..8]}@example.com";
        await TestUsers.InviteAsync(admin, email);
        var token = await TestUsers.WaitForInvitationTokenAsync(email);

        // A password would never open this tenant: the new member can't choose one.
        using (var anonymous = _factory.CreateClient())
        using (var byPassword = await anonymous.PostAsJsonAsync($"{Identity}/invitations/accept", new { token, password = TestUsers.DefaultUserPassword }))
        {
            await ShouldFailAsync(byPassword, HttpStatusCode.Forbidden, "Identity.SsoRequired");
        }

        var subject = $"sso-{Guid.NewGuid():N}";
        using var bySso = await SsoAsync(TestSsoProvider.IdToken(subject, email), tenant: null, invitation: token);
        var body = await bySso.Content.ReadAsStringAsync();
        bySso.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using (var answer = JsonDocument.Parse(body))
        {
            answer.RootElement.GetProperty("tenant").GetString().ShouldBe(tenant);
            answer.RootElement.GetProperty("accessToken").GetString().ShouldNotBeNullOrEmpty();
        }

        // The provider proved the address: the account is confirmed, has no password, and is linked.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var normalized = email.ToUpperInvariant();
            var account = await db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.NormalizedEmail == normalized);
            account.EmailConfirmed.ShouldBeTrue();
            account.PasswordHash.ShouldBeNull();
            (await db.UserLogins.AnyAsync(l => l.UserId == account.Id && l.ProviderKey == subject)).ShouldBeTrue();
        }

        // The invitation is used up, and the new member signs in by the provider alone.
        using (var again = await SsoAsync(TestSsoProvider.IdToken(subject, email), tenant: null, invitation: token))
        {
            await ShouldFailAsync(again, HttpStatusCode.BadRequest, "Identity.InvitationInvalid");
        }

        using var signIn = await SsoAsync(TestSsoProvider.IdToken(subject, email: null, emailVerified: false), tenant);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK, await signIn.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Invitation_Should_Return403_And_StayPending_When_TheSsoSignInIsAnotherAccounts()
    {
        var tenant = await CreateTenantAsync("sso-other");
        using var admin = await _auth.CreateAuthenticatedClientAsync(AdminEmail(tenant), TestConstants.DefaultPassword, tenant);
        var email = $"sso-invited-{Guid.NewGuid().ToString("N")[..8]}@example.com";
        await TestUsers.InviteAsync(admin, email);
        var token = await TestUsers.WaitForInvitationTokenAsync(email);

        using (var other = await SsoAsync(TestSsoProvider.IdToken($"sso-{Guid.NewGuid():N}", "someone-else@example.com"), tenant: null, invitation: token))
        {
            await ShouldFailAsync(other, HttpStatusCode.Forbidden, "Identity.InvitationForAnotherAccount");
        }

        using (var unverified = await SsoAsync(TestSsoProvider.IdToken($"sso-{Guid.NewGuid():N}", email, emailVerified: false), tenant: null, invitation: token))
        {
            await ShouldFailAsync(unverified, HttpStatusCode.Unauthorized, "Identity.SsoEmailNotVerified");
        }

        // Still pending: the invited address's own sign-in accepts it, also in a tenant that allows passwords.
        using var owner = await SsoAsync(TestSsoProvider.IdToken($"sso-{Guid.NewGuid():N}", email), tenant: null, invitation: token);
        owner.StatusCode.ShouldBe(HttpStatusCode.OK, await owner.Content.ReadAsStringAsync());
    }

    private async Task ShouldSignInWithPasswordAsync(string tenant)
    {
        using var response = await IssueAsync(AdminEmail(tenant), tenant);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    /// <summary>Signs in by the test provider and returns a client with that session's access token.</summary>
    private async Task<HttpClient> SsoClientAsync(string email, string tenant)
    {
        using var response = await SsoAsync(TestSsoProvider.IdToken($"sso-{Guid.NewGuid():N}", email), tenant);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var answer = JsonDocument.Parse(body);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", answer.RootElement.GetProperty("accessToken").GetString());
        client.DefaultRequestHeaders.Add("tenant", tenant);
        return client;
    }

    private async Task<(string AccessToken, string RefreshToken)> PasswordSignInAsync(string email, string tenant)
    {
        using var response = await IssueAsync(email, tenant);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var answer = JsonDocument.Parse(body);
        return (answer.RootElement.GetProperty("accessToken").GetString()!, answer.RootElement.GetProperty("refreshToken").GetString()!);
    }

    private async Task<HttpResponseMessage> IssueAsync(string email, string? tenant, string password = TestConstants.DefaultPassword)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/issue")
        {
            Content = JsonContent.Create(new { email, password }),
        };
        if (tenant is not null)
        {
            request.Headers.Add("tenant", tenant);
        }

        request.Headers.Add("X-Trislab-App", "dashboard");
        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> RefreshAsync((string AccessToken, string RefreshToken) session)
    {
        using var client = _factory.CreateClient();
        return await client.PostAsJsonAsync($"{Identity}/token/refresh", new { token = session.AccessToken, refreshToken = session.RefreshToken });
    }

    private async Task<HttpResponseMessage> SsoAsync(string idToken, string? tenant, string? invitation = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/sso")
        {
            Content = JsonContent.Create(new { provider = TestSsoProvider.Name, idToken, invitation }),
        };
        if (tenant is not null)
        {
            request.Headers.Add("tenant", tenant);
        }

        request.Headers.Add("X-Trislab-App", "dashboard");
        return await client.SendAsync(request);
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

    private static string AdminEmail(string tenantId) => $"admin-{tenantId}@tenant.com";

    private async Task WaitForAuditAsync(SecurityAction action, string tenant)
    {
        var reasonCode = action.ToString();
        for (var attempt = 0; attempt < 75; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            // The payload is jsonb: read it, then look for the reason code.
            var payloads = await db.AuditRecords.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.Source == "Identity" && a.TenantId == tenant && a.OccurredAtUtc > DateTime.UtcNow.AddMinutes(-30))
                .Select(a => a.PayloadJson)
                .ToListAsync();
            if (payloads.Any(p => p != null && p.Contains($"\"{reasonCode}\"", StringComparison.Ordinal)))
            {
                return;
            }

            await Task.Delay(200);
        }

        throw new ShouldAssertException($"no {reasonCode} audit record in {tenant}");
    }

    private static async Task ShouldFailAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(status, body);
        using var problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("code").GetString().ShouldBe(code);
        if (code == "Identity.SsoRequired")
        {
            problem.RootElement.GetProperty("errors")[0].GetString().ShouldBe(TestSsoProvider.Name);
        }
    }
}
