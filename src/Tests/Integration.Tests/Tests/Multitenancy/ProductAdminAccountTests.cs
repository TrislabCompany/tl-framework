using System.Net.Http.Json;
using System.Text.Json;
using Integration.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Auditing.Persistence;
using UserDto = Trislab.Modules.Identity.Contracts.DTOs.UserDto;

namespace Integration.Tests.Tests.Multitenancy;

/// <summary>
/// ADR-015 of tl-product-ideas: the product admin's two audited actions from root. Locking a global account ends its
/// sessions, stops its access tokens and refuses its sign-ins in every tenant until it is unlocked; an invitation
/// in a customer tenant's name is the tenant's own and is recorded in its audit trail. Only root may do either.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class ProductAdminAccountTests : IAsyncLifetime
{
    private const string Base = TestConstants.IdentityBasePath;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    private string _tenant = default!;
    private string _adminEmail = default!;

    public ProductAdminAccountTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    public async ValueTask InitializeAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        _tenant = $"padmin-{unique}";
        _adminEmail = $"admin-{unique}@padmin.test";

        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var created = await rootClient.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = _tenant,
            name = $"Product admin {unique}",
            connectionString = (string?)null,
            adminEmail = _adminEmail,
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{_tenant}.issuer",
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        await TenantProvisioningWait.WaitForProvisioningAsync(rootClient, _tenant);
        await WaitUntilSignInAsync(_adminEmail, TestConstants.DefaultPassword);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static string LockPath(string userId) => $"{Base}/accounts/{userId}/lock";

    private static string UnlockPath(string userId) => $"{Base}/accounts/{userId}/unlock";

    [Fact]
    public async Task Lock_Should_StopTheAccountEverywhere_UntilUnlocked()
    {
        // Arrange — a member who is an Admin of the tenant, signed in with a refresh token.
        using var adminClient = await _auth.CreateAuthenticatedClientAsync(_adminEmail, TestConstants.DefaultPassword, _tenant);
        var member = await TestUsers.InviteAndAcceptAsync(_factory, adminClient, "padmin-lock");
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        (await rootClient.PostAsJsonAsync($"{Base}/tenants/{_tenant}/restore-admin", new { email = member.Email, reason = "Test setup" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var signedIn = await _auth.GetTokenAsync(member.Email, member.Password, _tenant);
        using var memberClient = Bearer(signedIn.AccessToken);
        (await memberClient.GetAsync($"{Base}/users")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Act
        var locked = await rootClient.PostAsJsonAsync(LockPath(member.UserId), new { reason = "Ticket 2001: stolen laptop" });

        // Assert — the access token already out has no permissions, the refresh token is dead, a sign-in is refused.
        locked.StatusCode.ShouldBe(HttpStatusCode.NoContent, await locked.Content.ReadAsStringAsync());
        (await memberClient.GetAsync($"{Base}/users")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using (var anonymous = _factory.CreateClient())
        {
            (await anonymous.PostAsJsonAsync($"{Base}/token/refresh", new { refreshToken = signedIn.RefreshToken }))
                .StatusCode.ShouldNotBe(HttpStatusCode.OK);
        }

        (await SignInStatusAsync(member.Email, member.Password)).ShouldBe(HttpStatusCode.Locked);
        (await WaitForAuditAsync(SecurityAction.AccountLocked, member.UserId)).ShouldContain("Ticket 2001");

        var users = await adminClient.GetFromJsonAsync<List<UserDto>>($"{Base}/users", Json);
        users!.Single(u => u.Id == member.UserId).IsLocked.ShouldBeTrue();

        // Unlocked, the account signs in again.
        var unlocked = await rootClient.PostAsJsonAsync(UnlockPath(member.UserId), new { reason = "Ticket 2001: laptop found" });
        unlocked.StatusCode.ShouldBe(HttpStatusCode.NoContent, await unlocked.Content.ReadAsStringAsync());
        (await SignInStatusAsync(member.Email, member.Password)).ShouldBe(HttpStatusCode.OK);
        (await WaitForAuditAsync(SecurityAction.AccountUnlocked, member.UserId)).ShouldContain("laptop found");
    }

    [Fact]
    public async Task Lock_Should_Return403_When_CallerIsATenantAdmin()
    {
        using var adminClient = await _auth.CreateAuthenticatedClientAsync(_adminEmail, TestConstants.DefaultPassword, _tenant);
        var member = await TestUsers.InviteAndAcceptAsync(_factory, adminClient, "padmin-tenant");

        var response = await adminClient.PostAsJsonAsync(LockPath(member.UserId), new { reason = "Not mine to lock" });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SignInStatusAsync(member.Email, member.Password)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lock_Should_RefuseTheProductAdminsOwnAccount_AndRequireAReason()
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();
        var self = await TestUsers.FindUserIdAsync(_factory, _factory.AdminEmail);

        (await rootClient.PostAsJsonAsync(LockPath(self), new { reason = "Oops" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await rootClient.PostAsJsonAsync(LockPath(self), new { reason = "" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await rootClient.PostAsJsonAsync(LockPath("no-such-account"), new { reason = "Ticket" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Invite_Should_SendTheTenantsInvitation_AndAuditItThere()
    {
        // Arrange
        var email = $"invited-{Guid.NewGuid():N}@padmin.test";
        using var rootClient = await _auth.CreateRootAdminClientAsync();

        // Act
        var response = await rootClient.PostAsJsonAsync($"{Base}/tenants/{_tenant}/invitations", new
        {
            email,
            reason = "Ticket 2002: onboarding call with the customer",
            firstName = "Invited",
            lastName = "Member",
        });

        // Assert — the invitation is the tenant's: accepting it makes a member who signs in to the tenant.
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var token = await TestUsers.WaitForInvitationTokenAsync(email);
        using var anonymous = _factory.CreateClient();
        var accept = await anonymous.PostAsJsonAsync($"{Base}/invitations/accept", new
        {
            token,
            password = TestUsers.DefaultUserPassword,
            firstName = "Invited",
            lastName = "Member",
        });
        accept.StatusCode.ShouldBe(HttpStatusCode.OK, await accept.Content.ReadAsStringAsync());
        (await SignInStatusAsync(email, TestUsers.DefaultUserPassword)).ShouldBe(HttpStatusCode.OK);

        (await WaitForAuditAsync(SecurityAction.InvitedByProductAdmin, email, _tenant)).ShouldContain("Ticket 2002");
    }

    [Theory]
    [InlineData(TestConstants.RootTenantId)]
    [InlineData("no-such-tenant")]
    public async Task Invite_Should_Return404_When_TenantIsRootOrUnknown(string tenant)
    {
        using var rootClient = await _auth.CreateRootAdminClientAsync();

        var response = await rootClient.PostAsJsonAsync($"{Base}/tenants/{tenant}/invitations", new
        {
            email = $"nobody-{Guid.NewGuid():N}@padmin.test",
            reason = "Ticket",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Invite_Should_Return403_When_CallerIsATenantAdmin()
    {
        using var adminClient = await _auth.CreateAuthenticatedClientAsync(_adminEmail, TestConstants.DefaultPassword, _tenant);

        var response = await adminClient.PostAsJsonAsync($"{Base}/tenants/{_tenant}/invitations", new
        {
            email = $"nobody-{Guid.NewGuid():N}@padmin.test",
            reason = "Ticket",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private HttpClient Bearer(string accessToken)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        client.DefaultRequestHeaders.Add("tenant", _tenant);
        return client;
    }

    private async Task<HttpStatusCode> SignInStatusAsync(string email, string password)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Base}/token/issue");
        request.Headers.Add("tenant", _tenant);
        request.Headers.Add("X-Trislab-App", AuthHelper.AppFor(_tenant));
        request.Content = JsonContent.Create(new { email, password });
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private async Task WaitUntilSignInAsync(string email, string password)
    {
        for (var i = 0; i < 30; i++)
        {
            if (await SignInStatusAsync(email, password) == HttpStatusCode.OK)
            {
                return;
            }

            await Task.Delay(500);
        }

        throw new ShouldAssertException($"{email} could not sign in to {_tenant}.");
    }

    // Audit records are written in the background: poll for the event that names this account or address.
    private async Task<string> WaitForAuditAsync(SecurityAction action, string text, string? tenant = null)
    {
        var reasonCode = action.ToString();
        for (var attempt = 0; attempt < 75; attempt++)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            var payloads = await db.AuditRecords.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.Source == "Identity" && a.OccurredAtUtc > DateTime.UtcNow.AddMinutes(-30)
                    && (tenant == null || a.TenantId == tenant))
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
