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
/// ADR-015 of tl-product-ideas: single sign-on. The BFF sends the provider's ID token to <c>POST /token/sso</c>; the
/// API signs in only with a valid, fresh, unused token, links the account by a verified e-mail address at the first
/// sign-in and by the provider's subject after that, and never creates an account.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class SsoSignInTests
{
    private readonly TrislabWebApplicationFactory _factory;

    public SsoSignInTests(TrislabWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Sso_Should_LinkByVerifiedEmail_ThenSignInBySubject()
    {
        var subject = NewSubject();

        using var first = await SsoAsync(TestSsoProvider.IdToken(subject, TestConstants.RootAdminEmail));
        first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        (await first.Content.ReadAsStringAsync()).ShouldContain("accessToken");

        // Linked now: the subject alone finds the account, even without an e-mail address in the token.
        using var second = await SsoAsync(TestSsoProvider.IdToken(subject, email: null, emailVerified: false));
        second.StatusCode.ShouldBe(HttpStatusCode.OK, await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sso_Should_FindTheLinkedAccount_When_TheSignInNamesNoTenant()
    {
        var subject = NewSubject();
        using var first = await SsoAsync(TestSsoProvider.IdToken(subject, TestConstants.RootAdminEmail));
        first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());

        // Without a tenant there is no membership to find the account through: the link alone must find it.
        using var second = await SsoAsync(TestSsoProvider.IdToken(subject, email: null, emailVerified: false), tenant: null);
        second.StatusCode.ShouldBe(HttpStatusCode.OK, await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sso_Should_Return401_When_TheEmailIsNotVerified()
    {
        using var response = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), TestConstants.RootAdminEmail, emailVerified: false));

        await ShouldFailAsync(response, HttpStatusCode.Unauthorized, "Identity.SsoEmailNotVerified");
    }

    [Fact]
    public async Task Sso_Should_Return401_And_CreateNoAccount_When_NoAccountUsesTheEmail()
    {
        var email = $"sso-nobody-{Guid.NewGuid():N}@example.com";

        using var response = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), email));

        await ShouldFailAsync(response, HttpStatusCode.Unauthorized, "Identity.SsoNoAccount");
        await Should.ThrowAsync<InvalidOperationException>(() => TestUsers.FindUserIdAsync(_factory, email));
    }

    [Fact]
    public async Task Sso_Should_Return401_When_TheTokenIsReplayed()
    {
        var token = TestSsoProvider.IdToken(NewSubject(), TestConstants.RootAdminEmail);

        using var first = await SsoAsync(token);
        first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());

        using var replay = await SsoAsync(token);
        await ShouldFailAsync(replay, HttpStatusCode.Unauthorized, "Identity.SsoFailed");
    }

    public static TheoryData<string> InvalidTokens => new()
    {
        "wrong-audience",
        "foreign-key",
        "too-old",
        "expired",
        "not-a-jwt",
    };

    [Theory]
    [MemberData(nameof(InvalidTokens))]
    public async Task Sso_Should_Return401_When_TheTokenIsNotValid(string kind)
    {
        var subject = NewSubject();
        var token = kind switch
        {
            "wrong-audience" => TestSsoProvider.IdToken(subject, TestConstants.RootAdminEmail, audience: "another-app"),
            "foreign-key" => TestSsoProvider.IdToken(subject, TestConstants.RootAdminEmail, signingKey: TestSsoProvider.ForeignKey()),
            "too-old" => TestSsoProvider.IdToken(subject, TestConstants.RootAdminEmail, issuedAt: DateTime.UtcNow.AddMinutes(-20)),
            "expired" => TestSsoProvider.IdToken(subject, TestConstants.RootAdminEmail, issuedAt: DateTime.UtcNow.AddHours(-2)),
            _ => "not-a-jwt",
        };

        using var response = await SsoAsync(token);

        await ShouldFailAsync(response, HttpStatusCode.Unauthorized, "Identity.SsoFailed");
    }

    [Fact]
    public async Task Sso_Should_Return401_When_TheProviderIsNotConfigured()
    {
        using var response = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), TestConstants.RootAdminEmail), provider: "unknown");

        await ShouldFailAsync(response, HttpStatusCode.Unauthorized, "Identity.SsoFailed");
    }

    [Fact]
    public async Task Sso_Should_KeepTheAppBoundary()
    {
        using var missing = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), TestConstants.RootAdminEmail), app: null);
        await ShouldFailAsync(missing, HttpStatusCode.BadRequest, "Identity.AppRequired");

        using var dashboard = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), TestConstants.RootAdminEmail), app: "dashboard");
        dashboard.StatusCode.ShouldBe(HttpStatusCode.Forbidden, await dashboard.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sso_Should_AskTheAuthenticatorCode_And_LinkOnlyAfterIt()
    {
        var user = await CreateRootUserAsync("sso-2fa");
        var key = await TestTwoFactor.EnableAsync(_factory, user.Email);
        var subject = NewSubject();
        var token = TestSsoProvider.IdToken(subject, user.Email);

        // The provider's sign-in alone is not enough: the token stays unused while the code is missing or wrong.
        using var missing = await SsoAsync(token);
        await ShouldFailAsync(missing, HttpStatusCode.Unauthorized, "Identity.TwoFactorRequired");
        using var wrong = await SsoAsync(token, twoFactorCode: TestTwoFactor.WrongCode(key));
        await ShouldFailAsync(wrong, HttpStatusCode.Unauthorized, "Identity.TwoFactorInvalid");
        (await IsLinkedAsync(subject)).ShouldBeFalse();

        using var right = await SsoAsync(token, twoFactorCode: TestTwoFactor.Code(key));
        right.StatusCode.ShouldBe(HttpStatusCode.OK, await right.Content.ReadAsStringAsync());
        (await IsLinkedAsync(subject)).ShouldBeTrue();
    }

    [Fact]
    public async Task Sso_Should_LockTheAccount_When_TheCodeIsGuessed()
    {
        var user = await CreateRootUserAsync("sso-guess");
        var key = await TestTwoFactor.EnableAsync(_factory, user.Email);
        var token = TestSsoProvider.IdToken(NewSubject(), user.Email);

        for (var attempt = 1; attempt < 5; attempt++)
        {
            using var wrong = await SsoAsync(token, twoFactorCode: TestTwoFactor.WrongCode(key));
            await ShouldFailAsync(wrong, HttpStatusCode.Unauthorized, "Identity.TwoFactorInvalid");
        }

        using var fifth = await SsoAsync(token, twoFactorCode: TestTwoFactor.WrongCode(key));
        await ShouldFailAsync(fifth, HttpStatusCode.Locked, "Identity.AccountLocked");

        // Locked out, even the right code doesn't open it.
        using var right = await SsoAsync(token, twoFactorCode: TestTwoFactor.Code(key));
        await ShouldFailAsync(right, HttpStatusCode.Locked, "Identity.AccountLocked");
    }

    [Fact]
    public async Task Sso_Should_AuditTheLink_InTheAccountsTenants()
    {
        var user = await CreateRootUserAsync("sso-audit");

        using var response = await SsoAsync(TestSsoProvider.IdToken(NewSubject(), user.Email));

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await WaitForAuditAsync(SecurityAction.SignInLinked, user.UserId)).ShouldContain(TestSsoProvider.Name);
    }

    [Fact]
    public async Task Sso_Should_Return503_When_TheProviderCantBeReached()
    {
        using var response = await SsoAsync(
            TestSsoProvider.IdToken(NewSubject(), TestConstants.RootAdminEmail), provider: TestSsoProvider.DownName);

        await ShouldFailAsync(response, HttpStatusCode.ServiceUnavailable, "Identity.SsoUnavailable");
    }

    private static string NewSubject() => $"sso-{Guid.NewGuid():N}";

    private async Task<InvitedUser> CreateRootUserAsync(string prefix)
    {
        using var root = await new AuthHelper(_factory).CreateRootAdminClientAsync();
        return await TestUsers.InviteAndAcceptAsync(_factory, root, prefix);
    }

    private async Task<bool> IsLinkedAsync(string subject)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.UserLogins.AnyAsync(l => l.LoginProvider == TestSsoProvider.Name && l.ProviderKey == subject);
    }

    private async Task<string> WaitForAuditAsync(SecurityAction action, string userId)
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
                && p.Contains(userId, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(200);
        }

        throw new ShouldAssertException($"no {reasonCode} audit record for {userId}");
    }

    private async Task<HttpResponseMessage> SsoAsync(
        string idToken,
        string provider = TestSsoProvider.Name,
        string? app = "admin",
        string? tenant = TestConstants.RootTenantId,
        string? twoFactorCode = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{TestConstants.IdentityBasePath}/token/sso")
        {
            Content = JsonContent.Create(new { provider, idToken, twoFactorCode }),
        };
        if (tenant is not null)
        {
            request.Headers.Add("tenant", tenant);
        }

        if (app is not null)
        {
            request.Headers.Add("X-Trislab-App", app);
        }

        return await client.SendAsync(request);
    }

    private static async Task ShouldFailAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(status, body);
        using var problem = JsonDocument.Parse(body);
        problem.RootElement.GetProperty("code").GetString().ShouldBe(code);
    }
}
