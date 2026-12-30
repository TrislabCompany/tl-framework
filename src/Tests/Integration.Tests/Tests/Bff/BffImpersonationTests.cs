using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Framework.Bff;
using Trislab.Modules.Identity.Data;

namespace Integration.Tests.Tests.Bff;

/// <summary>
/// ADR-015 of tl-product-ideas: an impersonation never puts a token in the browser. The admin console's BFF keeps it in
/// its session, hands it to the dashboard's BFF with a one-time code, and ending it ends both. These tests run two
/// real BFFs in memory in front of the test API.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class BffImpersonationTests : IAsyncLifetime
{
    private const string Identity = TestConstants.IdentityBasePath;
    private const string Imp = Identity + "/impersonation";
    private const string CookieName = "__Host-bff";
    private const string AdminOrigin = "http://localhost:5100";

    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;
    private WebApplication _admin = default!;
    private WebApplication _adminAcceptingHandoffs = default!;
    private WebApplication _dashboard = default!;
    private string _tenantId = default!;
    private string _tenantAdminEmail = default!;
    private string _tenantAdminUserId = default!;

    public BffImpersonationTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    public async ValueTask InitializeAsync()
    {
        var uniqueId = Guid.NewGuid().ToString("N")[..8];
        _tenantId = $"bffimp-{uniqueId}";
        _tenantAdminEmail = $"admin-{uniqueId}@bffimp.com";
        using var root = await _auth.CreateRootAdminClientAsync();
        var created = await root.PostAsJsonAsync(TestConstants.TenantsBasePath, new
        {
            id = _tenantId,
            name = $"Bff Imp {uniqueId}",
            connectionString = (string?)null,
            adminEmail = _tenantAdminEmail,
            adminPassword = TestConstants.DefaultPassword,
            issuer = $"{_tenantId}.issuer",
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        await TenantProvisioningWait.WaitForProvisioningAsync(root, _tenantId);

        // The first sign-in of a fresh tenant can race its seeding: retry briefly.
        string? userId = null;
        for (var attempt = 0; attempt < 30 && userId is null; attempt++)
        {
            try
            {
                var token = await _auth.GetTokenAsync(_tenantAdminEmail, TestConstants.DefaultPassword, _tenantId);
                userId = new JwtSecurityTokenHandler().ReadJwtToken(token.AccessToken).Subject;
            }
            catch (HttpRequestException)
            {
                await Task.Delay(500);
            }
        }

        _tenantAdminUserId = userId.ShouldNotBeNull();

        // The admin console hands over to the dashboard; the dashboard accepts the admin console's origin.
        _admin = await StartBffAsync("admin", targets: true);
        _adminAcceptingHandoffs = await StartBffAsync("admin", origins: true);
        _dashboard = await StartBffAsync("dashboard", origins: true);
    }

    public async ValueTask DisposeAsync()
    {
        await _admin.DisposeAsync();
        await _adminAcceptingHandoffs.DisposeAsync();
        await _dashboard.DisposeAsync();
    }

    [Fact]
    public async Task Start_Should_KeepTheTokenInTheSession_AndGiveTheBrowserOnlyANewCookie()
    {
        using var browser = _admin.GetTestClient();
        var signedIn = await SignInAsync(browser);

        using var start = await StartAsync(browser, signedIn);

        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync());
        var body = await start.Content.ReadAsStringAsync();
        body.ShouldNotContain("accessToken", Case.Insensitive);
        body.ShouldNotContain("refreshToken", Case.Insensitive);
        body.ShouldNotContain("eyJ", Case.Sensitive, "no JWT in the answer");
        var cookie = CookieOf(start);
        cookie.ShouldNotBe(signedIn, "a new session id for an impersonation");
        start.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal))
            .ShouldContain("samesite=strict", Case.Insensitive);

        // The old id buys nothing; the new one is the impersonation, and the user's own tokens are still behind it.
        using var old = Get($"{Identity}/me", signedIn);
        (await browser.SendAsync(old)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var stored = (await Store(_admin).GetAsync(cookie, CancellationToken.None))!;
        stored.Impersonation.ShouldNotBeNull();
        stored.RefreshToken.ShouldNotBeEmpty();
        using var me = Get($"{Identity}/me", cookie);
        var meBody = await (await browser.SendAsync(me)).Content.ReadFromJsonAsync<JsonElement>();
        meBody.GetProperty("impersonation").ValueKind.ShouldBe(JsonValueKind.Object);
        using var session = Get("/bff/session", cookie);
        (await (await browser.SendAsync(session)).Content.ReadAsStringAsync()).ShouldContain("\"impersonating\":true");
    }

    [Fact]
    public async Task Impersonation_Should_OnlyRead_ThroughTheBff()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await StartedCookieAsync(browser);

        using var write = Post($"{Imp}/requests", cookie, new { });

        (await browser.SendAsync(write)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Start_Should_KeepTheTokenFromTheBrowser_WhenTheBrowserAcceptsCompression()
    {
        using var browser = _admin.GetTestClient();
        var signedIn = await SignInAsync(browser);
        var requestId = await ApprovedRequestAsync();
        using var request = Post($"{Imp}/start", signedIn, new { requestId });
        request.Headers.Add("Accept-Encoding", "gzip, deflate, br");

        using var response = await browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal));
        response.Content.Headers.ContentEncoding.ShouldBeEmpty();
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("accessToken", Case.Insensitive);
    }

    [Fact]
    public async Task Start_ThroughAVariantOfTheRoute_Should_NeverPutATokenInTheBrowser()
    {
        using var browser = _admin.GetTestClient();
        var signedIn = await SignInAsync(browser);
        var requestId = await ApprovedRequestAsync();

        foreach (var path in new[] { $"{Imp}/start/", $"{Imp.ToUpperInvariant()}/START", Imp.Replace("/v1/", "/v1.0/", StringComparison.Ordinal) + "/start", Imp.Replace("/v1/", "/V1/", StringComparison.Ordinal) + "/start" })
        {
            using var request = Post(path, signedIn, new { requestId });
            using var response = await browser.SendAsync(request);
            (await response.Content.ReadAsStringAsync()).ShouldNotContain("accessToken", Case.Insensitive);
            if (response.IsSuccessStatusCode)
            {
                break; // started: the first variant that reaches the API starts it, the others find it used
            }
        }
    }

    [Fact]
    public async Task End_Should_RestoreTheUsersOwnSession_AndEndTheGrantInTheApi()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await StartedCookieAsync(browser);
        var impersonationToken = (await Store(_admin).GetAsync(cookie, CancellationToken.None))!.Impersonation!.AccessToken;

        using var end = Post($"{Imp}/end", cookie, body: null);
        using var ended = await browser.SendAsync(end);

        ended.StatusCode.ShouldBe(HttpStatusCode.OK, await ended.Content.ReadAsStringAsync());
        var body = await ended.Content.ReadAsStringAsync();
        body.ShouldNotContain("accessToken", Case.Insensitive);
        body.ShouldContain("\"restored\":true");
        var restoredCookie = CookieOf(ended);
        restoredCookie.ShouldNotBe(cookie);
        (await Store(_admin).GetAsync(cookie, CancellationToken.None)).ShouldBeNull();
        (await Store(_admin).GetAsync(restoredCookie, CancellationToken.None))!.Impersonation.ShouldBeNull();

        // The user is the actor again, and the impersonation's token is dead in the API.
        using var me = Get($"{Identity}/me", restoredCookie);
        var meBody = await (await browser.SendAsync(me)).Content.ReadFromJsonAsync<JsonElement>();
        meBody.GetProperty("impersonation").ValueKind.ShouldBe(JsonValueKind.Null);
        using var api = _factory.CreateClient();
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", impersonationToken);
        (await api.GetAsync($"{Identity}/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task End_Should_BeRefused_WhenNothingIsImpersonated()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await SignInAsync(browser);

        using var end = Post($"{Imp}/end", cookie, body: null);

        (await browser.SendAsync(end)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Store(_admin).GetAsync(cookie, CancellationToken.None)).ShouldNotBeNull();
    }

    [Fact]
    public async Task SignOut_Should_EndTheImpersonation_AndTheSession()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await StartedCookieAsync(browser);
        var impersonationToken = (await Store(_admin).GetAsync(cookie, CancellationToken.None))!.Impersonation!.AccessToken;

        using var logout = Post("/bff/logout", cookie, body: null);
        (await browser.SendAsync(logout)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await Store(_admin).GetAsync(cookie, CancellationToken.None)).ShouldBeNull();
        using var api = _factory.CreateClient();
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", impersonationToken);
        (await api.GetAsync($"{Identity}/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AnImpersonationThatRanOut_Should_GiveTheUserTheirOwnSessionBack()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await StartedCookieAsync(browser);
        var store = Store(_admin);
        var stored = (await store.GetAsync(cookie, CancellationToken.None))!;
        await store.SetAsync(cookie, stored with { Impersonation = stored.Impersonation! with { ExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1) } }, CancellationToken.None);

        using var me = Get($"{Identity}/me", cookie);
        using var response = await browser.SendAsync(me);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("impersonation").ValueKind.ShouldBe(JsonValueKind.Null);
        (await store.GetAsync(cookie, CancellationToken.None))!.Impersonation.ShouldBeNull();
    }

    [Fact]
    public async Task ARefreshWhileImpersonating_Should_KeepTheImpersonation()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await StartedCookieAsync(browser);
        var store = Store(_admin);
        var stored = (await store.GetAsync(cookie, CancellationToken.None))!;
        await store.SetAsync(cookie, stored with { AccessTokenExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1) }, CancellationToken.None);

        using var me = Get($"{Identity}/me", cookie);
        (await browser.SendAsync(me)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var refreshed = (await store.GetAsync(cookie, CancellationToken.None))!;
        refreshed.RefreshToken.ShouldNotBe(stored.RefreshToken);
        refreshed.Impersonation.ShouldBe(stored.Impersonation);
    }

    [Fact]
    public async Task Handoff_Should_GiveTheDashboardItsOwnSession_WithoutATokenInTheBrowser()
    {
        using var adminBrowser = _admin.GetTestClient();
        var adminCookie = await StartedCookieAsync(adminBrowser);

        var (url, code, handoffBody) = await HandoffAsync(adminBrowser, adminCookie);

        handoffBody.ShouldNotContain("eyJ", Case.Sensitive, "no token in the handoff");
        handoffBody.ShouldNotContain("accessToken", Case.Insensitive);
        url.ShouldBe("http://localhost/bff/impersonation/redeem");

        // The admin console's page posts the code to the dashboard; the dashboard's BFF redeems it with the API.
        using var dashboardBrowser = _dashboard.GetTestClient();
        using var redeem = await RedeemAsync(dashboardBrowser, code);

        redeem.StatusCode.ShouldBe(HttpStatusCode.Redirect, await redeem.Content.ReadAsStringAsync());
        redeem.Headers.Location!.OriginalString.ShouldBe("/");
        var dashboardCookie = CookieOf(redeem);
        redeem.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal))
            .ShouldContain("httponly", Case.Insensitive);
        var stored = (await Store(_dashboard).GetAsync(dashboardCookie, CancellationToken.None))!;
        stored.IsImpersonationOnly.ShouldBeTrue();
        stored.RefreshToken.ShouldBeEmpty();

        // The dashboard sees the target user, read-only, and the cookie is all the browser holds.
        using var me = Get($"{Identity}/me", dashboardCookie);
        using var meResponse = await dashboardBrowser.SendAsync(me);
        meResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await meResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("impersonation").ValueKind.ShouldBe(JsonValueKind.Object);
        using var write = Post($"{Imp}/requests", dashboardCookie, new { });
        (await dashboardBrowser.SendAsync(write)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task HandoffCode_Should_WorkOnce()
    {
        using var adminBrowser = _admin.GetTestClient();
        var (_, code, _) = await HandoffAsync(adminBrowser, await StartedCookieAsync(adminBrowser));
        using var dashboardBrowser = _dashboard.GetTestClient();

        using var first = await RedeemAsync(dashboardBrowser, code);
        using var replay = await RedeemAsync(dashboardBrowser, code);

        first.Headers.Location!.OriginalString.ShouldBe("/");
        replay.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        replay.Headers.Location!.OriginalString.ShouldBe("/?impersonation=refused");
        replay.Headers.TryGetValues("Set-Cookie", out _).ShouldBeFalse("a replay starts no session");
    }

    [Fact]
    public async Task HandoffCode_Should_BeUselessWhenExpired()
    {
        using var adminBrowser = _admin.GetTestClient();
        var (_, code, _) = await HandoffAsync(adminBrowser, await StartedCookieAsync(adminBrowser));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            await db.ImpersonationHandoffs.ExecuteUpdateAsync(u => u.SetProperty(h => h.ExpiresAtUtc, DateTime.UtcNow.AddSeconds(-1)));
        }

        using var dashboardBrowser = _dashboard.GetTestClient();
        using var redeem = await RedeemAsync(dashboardBrowser, code);

        redeem.Headers.Location!.OriginalString.ShouldBe("/?impersonation=refused");
        redeem.Headers.TryGetValues("Set-Cookie", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task HandoffCode_Should_BeUselessToTheWrongApp()
    {
        using var adminBrowser = _admin.GetTestClient();
        var (_, code, _) = await HandoffAsync(adminBrowser, await StartedCookieAsync(adminBrowser));

        // The code is for the dashboard: another admin console BFF that accepts handoffs redeems nothing with it.
        using var wrongBrowser = _adminAcceptingHandoffs.GetTestClient();
        using var redeem = await RedeemAsync(wrongBrowser, code);

        redeem.Headers.Location!.OriginalString.ShouldBe("/?impersonation=refused");
        redeem.Headers.TryGetValues("Set-Cookie", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("http://evil.example")]
    [InlineData("http://localhost:5100/")]
    [InlineData("null")]
    [InlineData("")]
    public async Task Redeem_Should_RefuseAnOriginThatIsNotAllowed(string origin)
    {
        using var adminBrowser = _admin.GetTestClient();
        var (_, code, _) = await HandoffAsync(adminBrowser, await StartedCookieAsync(adminBrowser));
        using var dashboardBrowser = _dashboard.GetTestClient();

        using var redeem = await RedeemAsync(dashboardBrowser, code, origin);

        redeem.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        redeem.Headers.TryGetValues("Set-Cookie", out _).ShouldBeFalse();
        // The code was not spent by the refused post.
        using var allowed = await RedeemAsync(dashboardBrowser, code);
        allowed.Headers.Location!.OriginalString.ShouldBe("/");
    }

    [Fact]
    public async Task Redeem_Should_BeClosed_UnlessTheBffExpectsAHandoff()
    {
        using var adminBrowser = _admin.GetTestClient();
        var (_, code, _) = await HandoffAsync(adminBrowser, await StartedCookieAsync(adminBrowser));

        // The admin console's BFF lists no allowed origin: the page does not exist.
        using var redeem = await RedeemAsync(adminBrowser, code);

        redeem.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Redeem_Should_RefuseAMalformedCodeWithoutCallingTheApi()
    {
        using var dashboardBrowser = _dashboard.GetTestClient();

        foreach (var code in new[] { "", "short", new string('A', 44), new string('!', 43) })
        {
            using var redeem = await RedeemAsync(dashboardBrowser, code);
            redeem.Headers.Location!.OriginalString.ShouldBe("/?impersonation=refused");
            redeem.Headers.TryGetValues("Set-Cookie", out _).ShouldBeFalse();
        }
    }

    [Fact]
    public async Task HandoffAndRedeemRoutes_Should_BeClosedToTheBrowser()
    {
        using var adminBrowser = _admin.GetTestClient();
        var cookie = await StartedCookieAsync(adminBrowser);

        foreach (var route in new[] { $"{Imp}/handoff", $"{Imp}/handoff/", $"{Imp}/handoff/redeem", $"{Imp.ToUpperInvariant()}/HANDOFF/REDEEM", Imp.Replace("/v1/", "/v1.0/", StringComparison.Ordinal) + "/handoff/redeem" })
        {
            using var request = Post(route, cookie, new { app = "dashboard", code = "x" });
            (await adminBrowser.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.NotFound, route);
        }
    }

    [Fact]
    public async Task Handoff_Should_NeedTheCsrfHeader_AnImpersonation_AndAKnownTarget()
    {
        using var browser = _admin.GetTestClient();
        var plain = await SignInAsync(browser);
        var impersonating = await StartedCookieAsync(browser);

        using var noCsrf = Post("/bff/impersonation/handoff", impersonating, new { target = "dashboard" }, csrf: false);
        using var notImpersonating = Post("/bff/impersonation/handoff", plain, new { target = "dashboard" });
        using var unknown = Post("/bff/impersonation/handoff", impersonating, new { target = "elsewhere" });
        using var none = Post("/bff/impersonation/handoff", impersonating, body: null);

        (await browser.SendAsync(noCsrf)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await browser.SendAsync(notImpersonating)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await browser.SendAsync(unknown)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await browser.SendAsync(none)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task EndingInTheAdminConsole_Should_EndTheDashboardSessionToo()
    {
        using var adminBrowser = _admin.GetTestClient();
        var adminCookie = await StartedCookieAsync(adminBrowser);
        var (_, code, _) = await HandoffAsync(adminBrowser, adminCookie);
        using var dashboardBrowser = _dashboard.GetTestClient();
        using var redeem = await RedeemAsync(dashboardBrowser, code);
        var dashboardCookie = CookieOf(redeem);
        using var before = Get($"{Identity}/me", dashboardCookie);
        (await dashboardBrowser.SendAsync(before)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var end = Post($"{Imp}/end", adminCookie, body: null);
        (await adminBrowser.SendAsync(end)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var after = Get($"{Identity}/me", dashboardCookie);
        (await dashboardBrowser.SendAsync(after)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task EndingInTheDashboard_Should_EndTheSession_AndTheImpersonation()
    {
        using var adminBrowser = _admin.GetTestClient();
        var adminCookie = await StartedCookieAsync(adminBrowser);
        var (_, code, _) = await HandoffAsync(adminBrowser, adminCookie);
        using var dashboardBrowser = _dashboard.GetTestClient();
        using var redeem = await RedeemAsync(dashboardBrowser, code);
        var dashboardCookie = CookieOf(redeem);
        var token = (await Store(_dashboard).GetAsync(dashboardCookie, CancellationToken.None))!.Impersonation!.AccessToken;

        using var end = Post($"{Imp}/end", dashboardCookie, body: null);
        using var ended = await dashboardBrowser.SendAsync(end);

        ended.StatusCode.ShouldBe(HttpStatusCode.OK, await ended.Content.ReadAsStringAsync());
        (await ended.Content.ReadAsStringAsync()).ShouldContain("\"restored\":false");
        ended.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith(CookieName + "=;", StringComparison.Ordinal));
        (await Store(_dashboard).GetAsync(dashboardCookie, CancellationToken.None)).ShouldBeNull();
        using var api = _factory.CreateClient();
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (await api.GetAsync($"{Identity}/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ADashboardSessionThatHoldsOnlyAnImpersonation_Should_EndWithIt()
    {
        using var adminBrowser = _admin.GetTestClient();
        var (_, code, _) = await HandoffAsync(adminBrowser, await StartedCookieAsync(adminBrowser));
        using var dashboardBrowser = _dashboard.GetTestClient();
        using var redeem = await RedeemAsync(dashboardBrowser, code);
        var cookie = CookieOf(redeem);
        var store = Store(_dashboard);
        var stored = (await store.GetAsync(cookie, CancellationToken.None))!;
        await store.SetAsync(cookie, stored with { Impersonation = stored.Impersonation! with { ExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1) } }, CancellationToken.None);

        using var me = Get($"{Identity}/me", cookie);

        (await dashboardBrowser.SendAsync(me)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await store.GetAsync(cookie, CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public async Task Redeem_Should_ReplaceTheBrowsersOwnDashboardSession()
    {
        using var adminBrowser = _admin.GetTestClient();
        var (_, code, _) = await HandoffAsync(adminBrowser, await StartedCookieAsync(adminBrowser));
        using var dashboardBrowser = _dashboard.GetTestClient();
        using var signIn = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/issue")
        {
            Content = JsonContent.Create(new { email = _tenantAdminEmail, password = TestConstants.DefaultPassword }),
        };
        signIn.Headers.Add(BffDefaults.CsrfHeader, "1");
        signIn.Headers.Add("tenant", _tenantId);
        using var signedIn = await dashboardBrowser.SendAsync(signIn);
        var own = CookieOf(signedIn);

        using var redeem = await RedeemAsync(dashboardBrowser, code, cookie: own);

        redeem.Headers.Location!.OriginalString.ShouldBe("/");
        (await Store(_dashboard).GetAsync(own, CancellationToken.None)).ShouldBeNull();
        CookieOf(redeem).ShouldNotBe(own);
    }

    // ---- Helpers -------------------------------------------------------------------------------------------

    private static BffSessionStore Store(WebApplication bff) => bff.Services.GetRequiredService<BffSessionStore>();

    private async Task<WebApplication> StartBffAsync(string app, bool targets = false, bool origins = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Bff:ApiBaseAddress"] = "http://localhost/";
        builder.Configuration["Bff:App"] = app;
        if (targets)
        {
            builder.Configuration["Bff:Impersonation:Targets:dashboard:RedeemUrl"] = "http://localhost/bff/impersonation/redeem";
        }

        if (origins)
        {
            builder.Configuration["Bff:Impersonation:AllowedOrigins:0"] = AdminOrigin;
        }

        builder.Services.AddSingleton(new BffApiChannel(_factory.Server.CreateHandler(), new Uri("http://localhost/")));
        builder.Services.AddTrislabBff(builder.Configuration);
        var bff = builder.Build();
        bff.MapTrislabBff();
        await bff.StartAsync();
        return bff;
    }

    /// <summary>The product admin signs in to the admin console; returns the session cookie.</summary>
    private async Task<string> SignInAsync(HttpClient browser)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/issue")
        {
            Content = JsonContent.Create(new { email = _factory.AdminEmail, password = TestConstants.DefaultPassword }),
        };
        request.Headers.Add(BffDefaults.CsrfHeader, "1");
        request.Headers.Add("tenant", _factory.TenantId);
        using var response = await browser.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return CookieOf(response);
    }

    /// <summary>Signs in, requests access, has the user approve, starts through the BFF; returns the new cookie.</summary>
    private async Task<string> StartedCookieAsync(HttpClient browser)
    {
        var signedIn = await SignInAsync(browser);
        using var start = await StartAsync(browser, signedIn);
        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync());
        return CookieOf(start);
    }

    private async Task<HttpResponseMessage> StartAsync(HttpClient browser, string cookie)
    {
        var requestId = await ApprovedRequestAsync();
        using var request = Post($"{Imp}/start", cookie, new { requestId });
        return await browser.SendAsync(request);
    }

    private async Task<Guid> ApprovedRequestAsync()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        using var requested = await root.PostAsJsonAsync($"{Imp}/requests", new
        {
            targetUserId = _tenantAdminUserId,
            targetTenantId = _tenantId,
            reason = "BFF impersonation test",
        });
        requested.StatusCode.ShouldBe(HttpStatusCode.OK, await requested.Content.ReadAsStringAsync());
        var id = (await requested.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var approver = await _auth.CreateAuthenticatedClientAsync(_tenantAdminEmail, TestConstants.DefaultPassword, _tenantId);
        using var approved = await approver.PostAsync($"{Imp}/requests/{id}/approve", content: null);
        approved.StatusCode.ShouldBe(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        return id;
    }

    private static async Task<(string Url, string Code, string Body)> HandoffAsync(HttpClient adminBrowser, string cookie)
    {
        using var request = Post("/bff/impersonation/handoff", cookie, new { target = "dashboard" });
        using var response = await adminBrowser.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        var json = JsonElement.Parse(body);
        return (json.GetProperty("url").GetString()!, json.GetProperty("code").GetString()!, body);
    }

    /// <summary>The admin console's page posting the code to the dashboard, as a browser would.</summary>
    private static async Task<HttpResponseMessage> RedeemAsync(HttpClient dashboard, string code, string origin = AdminOrigin, string? cookie = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/bff/impersonation/redeem")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["code"] = code }),
        };
        if (origin.Length > 0)
        {
            request.Headers.Add("Origin", origin);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        }

        return await dashboard.SendAsync(request);
    }

    private static HttpRequestMessage Get(string path, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        return request;
    }

    private static HttpRequestMessage Post(string path, string cookie, object? body, bool csrf = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        if (csrf)
        {
            request.Headers.Add(BffDefaults.CsrfHeader, "1");
        }

        return request;
    }

    private static string CookieOf(HttpResponseMessage response)
    {
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal));
        return cookie[(CookieName.Length + 1)..cookie.IndexOf(';', StringComparison.Ordinal)];
    }
}
