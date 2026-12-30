using System.Net.Http.Json;
using System.Text.Json;
using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Framework.Bff;

namespace Integration.Tests.Tests.Bff;

/// <summary>
/// ADR-015 of tl-product-ideas: single sign-on runs through the BFF. The OpenID Connect code flow with PKCE goes
/// between the BFF and the provider (here a fake token endpoint), the API signs the user in with the ID token, and the
/// browser ends up with the session cookie only.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class BffSsoTests : IAsyncLifetime
{
    private const string Identity = TestConstants.IdentityBasePath;
    private const string CookieName = "__Host-bff";
    private const string ChoiceCookieName = "__Host-bff-choice";
    private const string TwoFactorCookieName = "__Host-bff-2fa";

    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;
    private readonly FakeTokenEndpoint _idp = new();
    private WebApplication _admin = default!;
    private WebApplication _dashboard = default!;

    public BffSsoTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    public async ValueTask InitializeAsync()
    {
        _admin = await StartBffAsync("admin");
        _dashboard = await StartBffAsync("dashboard");
    }

    public async ValueTask DisposeAsync()
    {
        await _admin.DisposeAsync();
        await _dashboard.DisposeAsync();
        _idp.Dispose();
    }

    [Fact]
    public async Task Sso_Should_RunTheCodeFlowWithPkce_AndGiveTheBrowserOnlyACookie()
    {
        using var browser = _admin.GetTestClient();

        using var callback = await SsoAsync(browser, TestConstants.RootAdminEmail, "returnUrl=%2Fhome");

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect, await callback.Content.ReadAsStringAsync());
        callback.Headers.Location!.OriginalString.ShouldBe("/home");
        _idp.LastRequest!["code_verifier"].ShouldNotBeNullOrEmpty();
        _idp.LastRequest["client_secret"].ShouldBe(TestSsoProvider.ClientSecret);
        (await callback.Content.ReadAsStringAsync()).ShouldNotContain("eyJ");

        var cookie = SetCookie(callback, CookieName);
        cookie.ShouldNotBeNull();
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);

        using var me = Get($"{Identity}/me", $"{CookieName}={Value(cookie)}");
        (await browser.SendAsync(me)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Sso_Should_RedirectWithTheApiError_When_NoAccountUsesTheEmail()
    {
        using var browser = _admin.GetTestClient();

        using var callback = await SsoAsync(browser, $"sso-nobody-{Guid.NewGuid():N}@example.com", "returnUrl=%2Fhome");

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        callback.Headers.Location!.OriginalString.ShouldBe("/?ssoError=Identity.SsoNoAccount");
        SetCookie(callback, CookieName).ShouldBeNull();
    }

    [Theory]
    [InlineData("https%3A%2F%2Fevil.example%2F")]
    [InlineData("%2F%2Fevil.example")]
    [InlineData("%2F%5Cevil.example")]
    public async Task Sso_Should_ReturnOnlyToThisHost(string returnUrl)
    {
        using var browser = _admin.GetTestClient();

        using var callback = await SsoAsync(browser, TestConstants.RootAdminEmail, $"returnUrl={returnUrl}");

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        callback.Headers.Location!.OriginalString.ShouldBe("/");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SsoRoute_Should_BeClosed_ToEveryoneButTheBff(bool ownBearer)
    {
        using var browser = _admin.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/sso")
        {
            Content = JsonContent.Create(new
            {
                provider = TestSsoProvider.Name,
                idToken = TestSsoProvider.IdToken($"sso-{Guid.NewGuid():N}", TestConstants.RootAdminEmail),
            }),
        };
        request.Headers.Add(BffDefaults.CsrfHeader, "1");
        if (ownBearer)
        {
            request.Headers.Add("Authorization", "Bearer not-a-session");
        }

        using var response = await browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        SetCookie(response, CookieName).ShouldBeNull();
    }

    [Fact]
    public async Task Callback_Should_Refuse_AStateItDidNotStart()
    {
        using var browser = _admin.GetTestClient();

        using var callback = await SsoAsync(browser, TestConstants.RootAdminEmail, "returnUrl=%2Fhome", state: "forged-state");

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        callback.Headers.Location!.OriginalString.ShouldBe("/?ssoError=Bff.SsoFailed");
        SetCookie(callback, CookieName).ShouldBeNull();
    }

    [Fact]
    public async Task Callback_Should_TakeOnlyThePostOfTheProvider()
    {
        using var browser = _admin.GetTestClient();

        // A real flow's state and cookies, answered by GET: the code would be in the URL.
        using var callback = await SsoAsync(browser, TestConstants.RootAdminEmail, "returnUrl=%2Fhome", byGet: true);

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        callback.Headers.Location!.OriginalString.ShouldBe("/?ssoError=Bff.SsoFailed");
        SetCookie(callback, CookieName).ShouldBeNull();
    }

    [Fact]
    public async Task Sso_Should_AcceptAnInvitation_FromAFormPost_WithTheTokenOutOfEveryUrl()
    {
        var tenant = await CreateTenantAsync($"sso-inv-{Guid.NewGuid().ToString("N")[..8]}");
        using var admin = await _auth.CreateAuthenticatedClientAsync(AdminEmail(tenant), TestConstants.DefaultPassword, tenant);
        var email = $"sso-bff-{Guid.NewGuid().ToString("N")[..8]}@example.com";
        await TestUsers.InviteAsync(admin, email);
        var invitation = await TestUsers.WaitForInvitationTokenAsync(email);
        using var browser = _dashboard.GetTestClient();

        using var callback = await SsoAsync(
            browser, email, query: string.Empty, form: new Dictionary<string, string> { ["invitation"] = invitation, ["returnUrl"] = "/welcome" });

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect, await callback.Content.ReadAsStringAsync());
        callback.Headers.Location!.OriginalString.ShouldBe("/welcome");
        _idp.LastAuthorizeUrl!.ShouldNotContain(invitation);
        var cookie = SetCookie(callback, CookieName);
        cookie.ShouldNotBeNull();

        using var me = Get($"{Identity}/me", $"{CookieName}={Value(cookie)}");
        (await browser.SendAsync(me)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("not a token, it has spaces in it")]
    public async Task Login_Should_Return400_When_TheInvitationIsNotAToken(string invitation)
    {
        using var browser = _dashboard.GetTestClient();

        using var response = await browser.PostAsync(
            $"/bff/sso/{TestSsoProvider.Name}/login", new FormUrlEncodedContent(new Dictionary<string, string> { ["invitation"] = invitation }));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_Should_Return400_When_TheTenantIsNotATenantId()
    {
        using var browser = _admin.GetTestClient();

        using var response = await browser.GetAsync($"/bff/sso/{TestSsoProvider.Name}/login?tenant=acme%0D%0AX-Evil%3A1");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Sso_Should_AskTheAuthenticatorCode_ThroughTheBff()
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        var user = await TestUsers.InviteAndAcceptAsync(_factory, root, "bff-sso-2fa");
        var key = await TestTwoFactor.EnableAsync(_factory, user.Email);
        using var browser = _admin.GetTestClient();

        using var callback = await SsoAsync(browser, user.Email, "returnUrl=%2Fhome");

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect, await callback.Content.ReadAsStringAsync());
        callback.Headers.Location!.OriginalString.ShouldBe("/home");
        SetCookie(callback, CookieName).ShouldBeNull();
        var pending = $"{TwoFactorCookieName}={Value(SetCookie(callback, TwoFactorCookieName)!)}";

        using var session = Get("/bff/session", pending);
        (await (await browser.SendAsync(session)).Content.ReadAsStringAsync()).ShouldContain("\"twoFactorRequired\":true");

        using var wrong = await TwoFactorAsync(browser, pending, TestTwoFactor.WrongCode(key));
        wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await wrong.Content.ReadAsStringAsync()).ShouldContain("Identity.TwoFactorInvalid");

        using var right = await TwoFactorAsync(browser, pending, TestTwoFactor.Code(key));
        right.StatusCode.ShouldBe(HttpStatusCode.OK, await right.Content.ReadAsStringAsync());
        (await right.Content.ReadAsStringAsync()).ShouldNotContain("eyJ");
        var cookie = SetCookie(right, CookieName);
        cookie.ShouldNotBeNull();
        SetCookie(right, TwoFactorCookieName)!.ShouldContain("expires=Thu, 01 Jan 1970", Case.Insensitive);

        using var me = Get($"{Identity}/me", $"{CookieName}={Value(cookie)}");
        (await browser.SendAsync(me)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TwoFactor_Should_NeedTheCsrfHeader_AndAWaitingSignIn()
    {
        using var browser = _admin.GetTestClient();

        using var noCsrf = new HttpRequestMessage(HttpMethod.Post, "/bff/sso/two-factor") { Content = JsonContent.Create(new { code = "123456" }) };
        (await browser.SendAsync(noCsrf)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var nothingWaiting = await TwoFactorAsync(browser, cookie: null, "123456");
        nothingWaiting.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await nothingWaiting.Content.ReadAsStringAsync()).ShouldContain("Bff.SsoExpired");
    }

    [Fact]
    public async Task Sso_Should_Return404_When_TheProviderIsUnknown()
    {
        using var browser = _admin.GetTestClient();

        using var response = await browser.GetAsync("/bff/sso/unknown/login");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sso_Should_LeaveTheTenantChoiceToTheFrontEnd_When_TheUserHasSeveralTenants()
    {
        var email = await CreateUserInTwoTenantsAsync();
        using var browser = _dashboard.GetTestClient();

        using var callback = await SsoAsync(browser, email, "returnUrl=%2Fchoose");

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect, await callback.Content.ReadAsStringAsync());
        callback.Headers.Location!.OriginalString.ShouldBe("/choose");
        SetCookie(callback, CookieName).ShouldBeNull();
        var choice = Value(SetCookie(callback, ChoiceCookieName)!);

        using var session = Get("/bff/session", $"{ChoiceCookieName}={choice}");
        using var sessionAnswer = JsonDocument.Parse(await (await browser.SendAsync(session)).Content.ReadAsStringAsync());
        var selection = sessionAnswer.RootElement.GetProperty("tenantSelection");
        sessionAnswer.RootElement.GetProperty("isSignedIn").GetBoolean().ShouldBeFalse();
        selection.GetProperty("tenants").GetArrayLength().ShouldBe(2);

        using var select = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/select")
        {
            Content = JsonContent.Create(new
            {
                selectionToken = selection.GetProperty("selectionToken").GetString(),
                tenant = selection.GetProperty("tenants")[0].GetProperty("id").GetString(),
            }),
        };
        select.Headers.Add(BffDefaults.CsrfHeader, "1");
        select.Headers.Add("Cookie", $"{ChoiceCookieName}={choice}");
        using var selected = await browser.SendAsync(select);

        selected.StatusCode.ShouldBe(HttpStatusCode.OK, await selected.Content.ReadAsStringAsync());
        SetCookie(selected, CookieName).ShouldNotBeNull();
        SetCookie(selected, ChoiceCookieName)!.ShouldContain("expires=Thu, 01 Jan 1970", Case.Insensitive);
    }

    [Fact]
    public async Task Link_Should_LinkTheProvider_ToTheSignedInUser_AndReturnToThePage()
    {
        var user = await CreateRootUserAsync("bff-link");
        using var browser = _admin.GetTestClient();
        var session = await PasswordCookieAsync(browser, user);

        // The provider's post to the callback is cross-site: it comes without the SameSite=Strict session cookie.
        using var callback = await SsoAsync(
            browser, user.Email, query: string.Empty, form: new Dictionary<string, string> { ["returnUrl"] = "/security#sso" }, link: session);

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect, await callback.Content.ReadAsStringAsync());
        callback.Headers.Location!.OriginalString.ShouldBe("/security#sso");
        SetCookie(callback, CookieName).ShouldBeNull();
        using var list = Get($"{Identity}/sso-links", session);
        using var links = await browser.SendAsync(list);
        (await links.Content.ReadAsStringAsync()).ShouldContain($"\"provider\":\"{TestSsoProvider.Name}\"");
    }

    [Fact]
    public async Task Link_Should_ReturnToThePage_WithTheApiError()
    {
        var user = await CreateRootUserAsync("bff-link-err");
        using var browser = _admin.GetTestClient();
        var session = await PasswordCookieAsync(browser, user);

        using var callback = await SsoAsync(
            browser, "someone-else@example.com", query: string.Empty, form: new Dictionary<string, string> { ["returnUrl"] = "/security#sso" }, link: session);

        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        callback.Headers.Location!.OriginalString.ShouldBe("/security?ssoError=Identity.SsoLinkEmailMismatch#sso");
    }

    [Fact]
    public async Task Link_Should_Return401_When_TheBrowserIsNotSignedIn()
    {
        using var browser = _admin.GetTestClient();

        using var login = await browser.PostAsync(
            $"/bff/sso/{TestSsoProvider.Name}/link", new FormUrlEncodedContent(new Dictionary<string, string> { ["returnUrl"] = "/security" }));

        login.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task LinkRoute_Should_BeClosed_ToTheBrowser_ButItsListAndRemovalPassThrough()
    {
        var user = await CreateRootUserAsync("bff-link-route");
        using var browser = _admin.GetTestClient();
        var session = await PasswordCookieAsync(browser, user);

        using var post = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/sso-links")
        {
            Content = JsonContent.Create(new { provider = TestSsoProvider.Name, idToken = TestSsoProvider.IdToken($"sso-{Guid.NewGuid():N}", user.Email) }),
        };
        post.Headers.Add(BffDefaults.CsrfHeader, "1");
        post.Headers.Add("Cookie", session);
        using var linked = await browser.SendAsync(post);
        linked.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var list = Get($"{Identity}/sso-links", session);
        (await browser.SendAsync(list)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var remove = new HttpRequestMessage(HttpMethod.Delete, $"{Identity}/sso-links/{TestSsoProvider.Name}");
        remove.Headers.Add(BffDefaults.CsrfHeader, "1");
        remove.Headers.Add("Cookie", session);
        (await browser.SendAsync(remove)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static async Task<HttpResponseMessage> TwoFactorAsync(HttpClient browser, string? cookie, string code)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/bff/sso/two-factor") { Content = JsonContent.Create(new { code }) };
        request.Headers.Add(BffDefaults.CsrfHeader, "1");
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return await browser.SendAsync(request);
    }

    /// <summary>
    /// Starts the code flow, plays the provider (an ID token with the flow's nonce for <paramref name="email"/>), and
    /// posts the provider's answer to the callback, as the browser would. With <paramref name="link"/> (the browser's
    /// session cookie), the flow links the provider to the signed-in user instead.
    /// </summary>
    private async Task<HttpResponseMessage> SsoAsync(
        HttpClient browser, string email, string query, string? state = null, bool byGet = false, Dictionary<string, string>? form = null,
        string? link = null)
    {
        var route = link is null ? "login" : "link";
        using var start = form is null
            ? new HttpRequestMessage(HttpMethod.Get, $"/bff/sso/{TestSsoProvider.Name}/login?{query}")
            : new HttpRequestMessage(HttpMethod.Post, $"/bff/sso/{TestSsoProvider.Name}/{route}")
            {
                Content = new FormUrlEncodedContent(form),
            };
        if (link is not null)
        {
            start.Headers.Add("Cookie", link);
        }

        using var login = await browser.SendAsync(start);
        login.StatusCode.ShouldBe(HttpStatusCode.Redirect, await login.Content.ReadAsStringAsync());

        var authorize = login.Headers.Location!;
        _idp.LastAuthorizeUrl = authorize.ToString();
        authorize.GetLeftPart(UriPartial.Path).ShouldBe(TestSsoProvider.Configuration.AuthorizationEndpoint);
        var parameters = QueryHelpers.ParseQuery(authorize.Query);
        parameters["code_challenge_method"].ToString().ShouldBe("S256");
        parameters["response_type"].ToString().ShouldBe("code");

        _idp.NextIdToken = TestSsoProvider.IdToken($"sso-{Guid.NewGuid():N}", email, nonce: parameters["nonce"]);
        var cookies = string.Join("; ", login.Headers.GetValues("Set-Cookie").Select(c => c[..c.IndexOf(';', StringComparison.Ordinal)]));
        var answer = new Dictionary<string, string>
        {
            ["code"] = "test-code",
            ["state"] = state ?? parameters["state"].ToString(),
        };
        var callback = byGet
            ? new HttpRequestMessage(HttpMethod.Get, $"/bff/sso/{TestSsoProvider.Name}/callback?code={Uri.EscapeDataString(answer["code"])}&state={Uri.EscapeDataString(answer["state"])}")
            : new HttpRequestMessage(HttpMethod.Post, $"/bff/sso/{TestSsoProvider.Name}/callback") { Content = new FormUrlEncodedContent(answer) };
        callback.Headers.Add("Cookie", cookies);
        return await browser.SendAsync(callback);
    }

    private async Task<string> CreateUserInTwoTenantsAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var tenantA = await CreateTenantAsync($"sso-a-{unique}");
        var tenantB = await CreateTenantAsync($"sso-b-{unique}");

        using var adminA = await _auth.CreateAuthenticatedClientAsync(AdminEmail(tenantA), TestConstants.DefaultPassword, tenantA);
        var user = await TestUsers.InviteAndAcceptAsync(_factory, adminA, "sso-user");

        // Tenant B invites the same address; the existing account accepts while signed in.
        using var adminB = await _auth.CreateAuthenticatedClientAsync(AdminEmail(tenantB), TestConstants.DefaultPassword, tenantB);
        var before = await TestUsers.InvitationCountAsync(user.Email);
        await TestUsers.InviteAsync(adminB, user.Email);
        var token = await TestUsers.WaitForInvitationTokenAsync(user.Email, before);
        using var owner = await _auth.CreateAuthenticatedClientAsync(user.Email, user.Password, tenantA);
        using var accept = await owner.PostAsJsonAsync($"{Identity}/invitations/accept", new { token });
        accept.StatusCode.ShouldBe(HttpStatusCode.OK, await accept.Content.ReadAsStringAsync());
        return user.Email;
    }

    private async Task<string> CreateTenantAsync(string tenantId)
    {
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

    private async Task<WebApplication> StartBffAsync(string app)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Bff:ApiBaseAddress"] = "http://localhost/";
        builder.Configuration["Bff:App"] = app;
        builder.Configuration[$"Bff:Sso:{TestSsoProvider.Name}:Authority"] = TestSsoProvider.Issuer;
        builder.Configuration[$"Bff:Sso:{TestSsoProvider.Name}:ClientId"] = TestSsoProvider.ClientId;
        builder.Configuration[$"Bff:Sso:{TestSsoProvider.Name}:ClientSecret"] = TestSsoProvider.ClientSecret;
        builder.Services.AddSingleton(new BffApiChannel(_factory.Server.CreateHandler(), new Uri("http://localhost/")));
        builder.Services.AddTrislabBff(builder.Configuration);

        // The provider's discovery document and token endpoint, without a network.
        builder.Services.Configure<OpenIdConnectOptions>(BffSso.SchemePrefix + TestSsoProvider.Name, o =>
        {
            o.Configuration = TestSsoProvider.Configuration;
            o.Backchannel = new HttpClient(_idp, disposeHandler: false);
        });

        var bff = builder.Build();
        bff.MapTrislabBff();
        await bff.StartAsync();
        return bff;
    }

    private async Task<InvitedUser> CreateRootUserAsync(string prefix)
    {
        using var root = await _auth.CreateRootAdminClientAsync();
        return await TestUsers.InviteAndAcceptAsync(_factory, root, prefix);
    }

    /// <summary>Signs the user in with their password through the BFF; the browser's session cookie.</summary>
    private static async Task<string> PasswordCookieAsync(HttpClient browser, InvitedUser user)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/issue")
        {
            Content = JsonContent.Create(new { email = user.Email, password = user.Password }),
        };
        request.Headers.Add(BffDefaults.CsrfHeader, "1");
        request.Headers.Add("tenant", TestConstants.RootTenantId);
        using var response = await browser.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return $"{CookieName}={Value(SetCookie(response, CookieName)!)}";
    }

    private static string? SetCookie(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    private static string Value(string setCookie) =>
        setCookie[(setCookie.IndexOf('=', StringComparison.Ordinal) + 1)..setCookie.IndexOf(';', StringComparison.Ordinal)];

    private static HttpRequestMessage Get(string path, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        return request;
    }

    /// <summary>The provider's token endpoint: answers the code with <see cref="NextIdToken"/> and keeps the request.</summary>
    private sealed class FakeTokenEndpoint : HttpMessageHandler
    {
        public string? NextIdToken { get; set; }

        /// <summary>The address the browser was sent to at the provider.</summary>
        public string? LastAuthorizeUrl { get; set; }

        public Dictionary<string, string>? LastRequest { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.ToString() != TestSsoProvider.Configuration.TokenEndpoint)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
            LastRequest = form.ToDictionary(p => p.Key, p => p.Value.ToString());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { id_token = NextIdToken, token_type = "Bearer", expires_in = 3600 }),
            };
        }
    }
}
