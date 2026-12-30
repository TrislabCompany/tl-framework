using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Auditing.Persistence;
using ApiKeyTokenResponse = Trislab.Modules.Identity.Contracts.DTOs.ApiKeyTokenResponse;
using CreatedApiKeyDto = Trislab.Modules.Identity.Contracts.DTOs.CreatedApiKeyDto;
using MeDto = Trislab.Modules.Identity.Contracts.DTOs.MeDto;
using ServiceAccountDto = Trislab.Modules.Identity.Contracts.DTOs.ServiceAccountDto;

namespace Integration.Tests.Tests.Authentication;

/// <summary>
/// Machine access (ADR-015 of tl-product-ideas): a tenant admin creates a service account with roles and an API key,
/// shown once; the key buys a short access token that acts with exactly those roles. Revoking the key or deleting
/// the account stops it, every step is audited, and a service account is never a person.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class ServiceAccountTests
{
    private const string Base = TestConstants.IdentityBasePath;

    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public ServiceAccountTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task Key_Should_BuyASmallTokenWithTheAccountsRoles()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var (role, account) = await CreateAccountWithRoleAsync(admin, "Permissions.Users.View");

        var created = await CreateKeyAsync(admin, account.Id);
        created.Secret.ShouldStartWith($"tlk_{created.Key.Prefix}_");

        // The list never shows a secret again.
        var listed = await admin.GetFromJsonAsync<List<ServiceAccountDto>>($"{Base}/service-accounts");
        var shown = listed!.Single(a => a.Id == account.Id);
        shown.Roles.ShouldContain(role);
        shown.Keys.Single().Prefix.ShouldBe(created.Key.Prefix);
        (await admin.GetStringAsync($"{Base}/service-accounts")).ShouldNotContain(created.Secret);

        var token = await ExchangeAsync(created.Secret);
        token.StatusCode.ShouldBe(HttpStatusCode.OK, await token.Content.ReadAsStringAsync());
        var body = await token.Content.ReadFromJsonAsync<ApiKeyTokenResponse>();
        SlimTokenTests.AssertSlim(body!.AccessToken);
        body.AccessTokenExpiresAt.ShouldBeLessThanOrEqualTo(DateTime.UtcNow.AddMinutes(16));

        using var machine = Bearer(body.AccessToken);
        var me = await machine.GetFromJsonAsync<MeDto>($"{Base}/me");
        me!.Id.ShouldBe(account.Id);
        me.DisplayName.ShouldBe(account.Name);
        me.Roles.ShouldBe([role]);
        (await machine.GetAsync(new Uri($"{Base}/users", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await machine.GetAsync(new Uri($"{Base}/roles", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await WaitForAuditAsync(SecurityAction.ServiceAccountCreated, account.Id);
        await WaitForAuditAsync(SecurityAction.ApiKeyCreated, created.Key.Prefix);
    }

    [Fact]
    public async Task RevokedKey_Should_BeRefused_AndAudited()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var (_, account) = await CreateAccountWithRoleAsync(admin, "Permissions.Users.View");
        var created = await CreateKeyAsync(admin, account.Id);

        using var revoke = await admin.DeleteAsync(new Uri($"{Base}/service-accounts/{account.Id}/keys/{created.Key.Id}", UriKind.Relative));
        revoke.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ExchangeAsync(created.Secret)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await WaitForAuditAsync(SecurityAction.ApiKeyRevoked, created.Key.Prefix);
        (await WaitForAuditAsync(SecurityAction.ApiKeyRejected, created.Key.Prefix)).ShouldContain("Revoked");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-key")]
    [InlineData("tlk_000000000000_wrong")]
    public async Task UnknownOrMalformedKey_Should_BeTheSame401(string key)
    {
        var response = await ExchangeAsync(key);

        response.StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task WrongSecret_Should_BeRefused()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var (_, account) = await CreateAccountWithRoleAsync(admin, "Permissions.Users.View");
        var created = await CreateKeyAsync(admin, account.Id);

        var forged = $"tlk_{created.Key.Prefix}_{new string('A', 43)}";

        (await ExchangeAsync(forged)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await WaitForAuditAsync(SecurityAction.ApiKeyRejected, created.Key.Prefix)).ShouldContain("WrongSecret");
    }

    [Fact]
    public async Task DeletedAccount_Should_LoseItsKeysAndPermissions()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var (_, account) = await CreateAccountWithRoleAsync(admin, "Permissions.Users.View");
        var created = await CreateKeyAsync(admin, account.Id);
        var token = (await (await ExchangeAsync(created.Secret)).Content.ReadFromJsonAsync<ApiKeyTokenResponse>())!.AccessToken;

        using var delete = await admin.DeleteAsync(new Uri($"{Base}/service-accounts/{account.Id}", UriKind.Relative));
        delete.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ExchangeAsync(created.Secret)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var machine = Bearer(token);
        (await machine.GetAsync(new Uri($"{Base}/users", UriKind.Relative))).StatusCode
            .ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        await WaitForAuditAsync(SecurityAction.ServiceAccountDeleted, account.Id);
    }

    [Fact]
    public async Task ServiceAccount_Should_NeverBeAPerson()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var (_, account) = await CreateAccountWithRoleAsync(admin, "Permissions.Users.View");

        var people = await admin.GetFromJsonAsync<List<UserDto>>($"{Base}/users");
        people!.ShouldNotContain(u => u.Id == account.Id);

        using var invite = await admin.PostAsJsonAsync($"{Base}/invitations", new { email = $"svc-{account.Id}@service-accounts.invalid" });
        invite.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // No password: the address never signs in.
        using var anonymous = _factory.CreateClient();
        using var signIn = await anonymous.PostAsJsonAsync($"{Base}/token/issue",
            new { email = $"svc-{account.Id}@service-accounts.invalid", password = TestConstants.DefaultPassword });
        signIn.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GivingRoles_Should_NeedThePermissionToManageUserRoles()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var managerRole = await CreateRoleAsync(admin, "Permissions.ServiceAccounts.View", "Permissions.ServiceAccounts.Manage");
        var manager = await TestUsers.InviteAndAcceptAsync(_factory, admin, "svcmanager", "Svc", "Manager");
        await AssignRoleAsync(admin, manager.UserId, managerRole);
        using var managerClient = await _auth.CreateAuthenticatedClientAsync(manager.Email, manager.Password, _factory.TenantId);

        using var withRoles = await managerClient.PostAsJsonAsync($"{Base}/service-accounts", new { name = "Escalation", roles = new[] { "Admin" } });
        withRoles.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var withoutRoles = await managerClient.PostAsJsonAsync($"{Base}/service-accounts", new { name = "No roles" });
        withoutRoles.StatusCode.ShouldBe(HttpStatusCode.Created, await withoutRoles.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task KeyLifetime_Should_BeBetweenOneDayAndAYear()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var (_, account) = await CreateAccountWithRoleAsync(admin, "Permissions.Users.View");

        foreach (var days in new[] { 0, 366 })
        {
            using var response = await admin.PostAsJsonAsync($"{Base}/service-accounts/{account.Id}/keys", new { name = "k", expiresInDays = days });
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }
    }

    // ─── helpers ─────────────────────────────────────────────────────

    private static async Task<(string Role, ServiceAccountDto Account)> CreateAccountWithRoleAsync(HttpClient admin, params string[] permissions)
    {
        var role = await CreateRoleAsync(admin, permissions);
        using var created = await admin.PostAsJsonAsync($"{Base}/service-accounts",
            new { name = $"Integration {Guid.NewGuid().ToString("N")[..6]}", roles = new[] { role } });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        return (role, (await created.Content.ReadFromJsonAsync<ServiceAccountDto>())!);
    }

    private static async Task<string> CreateRoleAsync(HttpClient admin, params string[] permissions)
    {
        var name = $"SvcRole-{Guid.NewGuid().ToString("N")[..8]}";
        using var created = await admin.PostAsJsonAsync($"{Base}/roles", new { id = string.Empty, name, description = "ADR-015" });
        created.IsSuccessStatusCode.ShouldBeTrue(await created.Content.ReadAsStringAsync());
        var role = await created.DeserializeAsync<RoleDto>();
        using var granted = await admin.PutAsJsonAsync($"{Base}/{role.Id}/permissions", new { roleId = role.Id, permissions });
        granted.IsSuccessStatusCode.ShouldBeTrue(await granted.Content.ReadAsStringAsync());
        return name;
    }

    private static async Task AssignRoleAsync(HttpClient admin, string userId, string roleName)
    {
        using var grant = await admin.PostAsJsonAsync($"{Base}/users/{userId}/roles",
            new { userId, userRoles = new[] { new { roleName, enabled = true } } });
        grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());
    }

    private static async Task<CreatedApiKeyDto> CreateKeyAsync(HttpClient admin, string accountId)
    {
        using var response = await admin.PostAsJsonAsync($"{Base}/service-accounts/{accountId}/keys", new { name = "ci", expiresInDays = 30 });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<CreatedApiKeyDto>())!;
    }

    private async Task<HttpResponseMessage> ExchangeAsync(string key)
    {
        using var anonymous = _factory.CreateClient();
        return await anonymous.PostAsJsonAsync($"{Base}/token/key", new { apiKey = key });
    }

    private HttpClient Bearer(string accessToken)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        client.DefaultRequestHeaders.Add("tenant", _factory.TenantId);
        return client;
    }

    // Audit records are written in the background: poll for the event that names this account or key.
    private async Task<string> WaitForAuditAsync(SecurityAction action, string text)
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
                && p.Contains(text, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(200);
        }

        throw new ShouldAssertException($"No audit record '{reasonCode}' for {text}.");
    }
}
