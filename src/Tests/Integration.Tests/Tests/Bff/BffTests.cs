using System.Net.Http.Json;
using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Framework.Bff;

namespace Integration.Tests.Tests.Bff;

/// <summary>
/// D-46 of tl-product-ideas: a front end talks to its BFF, and the browser holds only a session cookie. These tests
/// run a real BFF in memory in front of the test API.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class BffTests : IAsyncLifetime
{
    private const string Identity = TestConstants.IdentityBasePath;
    private const string CookieName = "__Host-bff";

    private readonly TrislabWebApplicationFactory _factory;
    private readonly AuthHelper _auth;
    private WebApplication _admin = default!;
    private WebApplication _dashboard = default!;

    public BffTests(TrislabWebApplicationFactory factory)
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
    }

    [Fact]
    public async Task SignIn_Should_SetAStrictHttpOnlyCookie_AndKeepTheTokensFromTheBrowser()
    {
        using var browser = _admin.GetTestClient();

        using var response = await SignInAsync(browser);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain("accessToken", Case.Insensitive);
        body.ShouldNotContain("refreshToken", Case.Insensitive);
        body.ShouldContain("\"tenant\"");

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
        cookie.ShouldContain("path=/", Case.Insensitive);
    }

    [Fact]
    public async Task Api_Should_GetTheSessionsBearer_AndNothingWithoutASession()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await SignedInCookieAsync(browser);

        using var signedIn = Get($"{Identity}/me", cookie);
        (await browser.SendAsync(signedIn)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var anonymous = Get($"{Identity}/me", cookie: null);
        (await browser.SendAsync(anonymous)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var session = Get("/bff/session", cookie);
        (await (await browser.SendAsync(session)).Content.ReadAsStringAsync()).ShouldContain("\"isSignedIn\":true");
    }

    [Fact]
    public async Task UnsafeRequests_Should_NeedTheCsrfHeader()
    {
        using var browser = _admin.GetTestClient();

        using var signIn = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/issue")
        {
            Content = JsonContent.Create(new { email = _factory.AdminEmail, password = TestConstants.DefaultPassword }),
        };
        (await browser.SendAsync(signIn)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var cookie = await SignedInCookieAsync(browser);
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/bff/logout");
        logout.Headers.Add("Cookie", $"{CookieName}={cookie}");
        (await browser.SendAsync(logout)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SignOut_Should_RevokeTheSessionInTheApi()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await SignedInCookieAsync(browser);
        var stored = await _admin.Services.GetRequiredService<BffSessionStore>().GetAsync(cookie, CancellationToken.None);
        stored.ShouldNotBeNull();

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/bff/logout");
        logout.Headers.Add("Cookie", $"{CookieName}={cookie}");
        logout.Headers.Add(BffDefaults.CsrfHeader, "1");
        using var loggedOut = await browser.SendAsync(logout);

        loggedOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        loggedOut.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith(CookieName + "=;", StringComparison.Ordinal));
        using var after = Get($"{Identity}/me", cookie);
        (await browser.SendAsync(after)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // The API ended the session: its refresh token buys nothing any more.
        using var api = _factory.CreateClient();
        var refresh = await api.PostAsJsonAsync($"{Identity}/token/refresh", new { refreshToken = stored.RefreshToken });
        refresh.StatusCode.ShouldNotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ExpiringAccessToken_Should_BeRefreshedByTheBff()
    {
        using var browser = _admin.GetTestClient();
        var cookie = await SignedInCookieAsync(browser);
        var store = _admin.Services.GetRequiredService<BffSessionStore>();
        var stored = (await store.GetAsync(cookie, CancellationToken.None))!;
        await store.SetAsync(cookie, stored with { AccessTokenExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1) }, CancellationToken.None);

        using var me = Get($"{Identity}/me", cookie);
        (await browser.SendAsync(me)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var refreshed = (await store.GetAsync(cookie, CancellationToken.None))!;
        refreshed.RefreshToken.ShouldNotBe(stored.RefreshToken);
        refreshed.AccessTokenExpiresAtUtc.ShouldBeGreaterThan(DateTime.UtcNow);
    }

    [Fact]
    public async Task RefreshRoute_Should_BeClosedToABrowserSession()
    {
        using var browser = _admin.GetTestClient();
        using var refresh = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/refresh")
        {
            Content = JsonContent.Create(new { refreshToken = "anything" }),
        };
        refresh.Headers.Add(BffDefaults.CsrfHeader, "1");

        (await browser.SendAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task App_Should_BeTheBffs_NotTheBrowsers()
    {
        // The dashboard's BFF names "dashboard", whatever the browser says: a product admin can't sign in there.
        using var browser = _dashboard.GetTestClient();

        using var response = await SignInAsync(browser, browserApp: "admin");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Headers.TryGetValues("Set-Cookie", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task ACallerWithItsOwnBearer_Should_PassThrough()
    {
        var token = await _auth.GetRootAdminTokenAsync();
        using var client = _admin.GetTestClient();
        using var request = Get($"{Identity}/me", cookie: null);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.AccessToken);

        (await client.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    [InlineData("gzip, deflate, br")]
    public async Task SignIn_Should_SetTheCookie_AndKeepTheTokens_WhenTheBrowserAcceptsCompression(string acceptEncoding)
    {
        using var browser = _admin.GetTestClient();

        using var response = await SignInAsync(browser, acceptEncoding: acceptEncoding);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal));
        response.Content.Headers.ContentEncoding.ShouldBeEmpty();
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain("accessToken", Case.Insensitive);
        body.ShouldNotContain("refreshToken", Case.Insensitive);
    }

    [Theory]
    [InlineData("/api/v1/identity/token/issue")]
    [InlineData("/api/v1/other/post")]
    public async Task UnreadableTokenAnswer_Should_NeverReachTheBrowser(string path)
    {
        var tokens = "{\"accessToken\":\"secret-access\",\"refreshToken\":\"secret-refresh\"}"u8.ToArray();
        using var encoded = new MemoryStream();
        await using (var gzip = new System.IO.Compression.GZipStream(encoded, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            await gzip.WriteAsync(tokens);
        }

        var api = new StubHandler(() =>
        {
            var answer = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(encoded.ToArray()) };
            answer.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            answer.Content.Headers.ContentEncoding.Add("gzip");
            return answer;
        });
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { }) };
        request.Headers.Add(BffDefaults.CsrfHeader, "1");

        using var response = await browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        var raw = await response.Content.ReadAsByteArrayAsync();
        System.Text.Encoding.UTF8.GetString(raw).ShouldNotContain("secret", Case.Insensitive);
        response.Content.Headers.ContentEncoding.ShouldBeEmpty();
    }

    private sealed class StubHandler(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer());
    }

    private async Task<WebApplication> StartBffAsync(string app, HttpMessageHandler? api = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Bff:ApiBaseAddress"] = "http://localhost/";
        builder.Configuration["Bff:App"] = app;
        builder.Services.AddSingleton(new BffApiChannel(api ?? _factory.Server.CreateHandler(), new Uri("http://localhost/")));
        builder.Services.AddTrislabBff(builder.Configuration);

        var bff = builder.Build();
        bff.MapTrislabBff();
        await bff.StartAsync();
        return bff;
    }

    private async Task<HttpResponseMessage> SignInAsync(HttpClient browser, string? browserApp = null, string? acceptEncoding = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Identity}/token/issue")
        {
            Content = JsonContent.Create(new { email = _factory.AdminEmail, password = TestConstants.DefaultPassword }),
        };
        request.Headers.Add(BffDefaults.CsrfHeader, "1");
        request.Headers.Add("tenant", _factory.TenantId);
        if (browserApp is not null)
        {
            request.Headers.Add(BffDefaults.AppHeader, browserApp);
        }

        if (acceptEncoding is not null)
        {
            request.Headers.Add("Accept-Encoding", acceptEncoding);
        }

        return await browser.SendAsync(request);
    }

    private async Task<string> SignedInCookieAsync(HttpClient browser)
    {
        using var response = await SignInAsync(browser);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal));
        return cookie[(CookieName.Length + 1)..cookie.IndexOf(';', StringComparison.Ordinal)];
    }

    private HttpRequestMessage Get(string path, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("tenant", _factory.TenantId);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        }

        return request;
    }
}
