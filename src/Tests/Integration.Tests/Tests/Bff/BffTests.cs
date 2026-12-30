using System.Net.Http.Json;
using System.Text;
using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Trislab.Framework.Bff;

namespace Integration.Tests.Tests.Bff;

/// <summary>
/// ADR-015 of tl-product-ideas: a front end talks to its BFF, and the browser holds only a session cookie. These tests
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

    private const string TokenAnswer = "{\"accessToken\":\"secret-access\",\"refreshToken\":\"secret-refresh\","
        + "\"accessTokenExpiresAt\":\"2099-01-01T00:00:00Z\",\"refreshTokenExpiresAt\":\"2099-01-02T00:00:00Z\"}";

    [Theory]
    [InlineData("/api/v1/identity/token/issue")]
    [InlineData("/api/v1/identity/token/select")]
    [InlineData("/api/v1/identity/token/switch")]
    [InlineData("/api/v1/identity/impersonation/start")]
    public async Task TokenRoutes_Should_AskTheApiForPlainBytes_AndKeepTheTokens(string path)
    {
        var seen = new List<bool>();
        var api = new StubHandler(request =>
        {
            seen.Add(request.Headers.AcceptEncoding.Count == 0);
            return Answer(HttpStatusCode.OK, "application/json", Encoding.UTF8.GetBytes(TokenAnswer));
        });
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, path, "gzip, deflate, br");

        seen.ShouldBe([true]);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("secret", Case.Insensitive);
    }

    [Fact]
    public async Task PlainGet_Should_KeepTheBrowsersAcceptEncoding_SoTheAnswerStaysCompressed()
    {
        string? forwarded = null;
        var api = new StubHandler(request =>
        {
            forwarded = request.Headers.AcceptEncoding.ToString();
            return Answer(HttpStatusCode.OK, "application/json", [1, 2, 3], "gzip");
        });
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/other/list");
        request.Headers.Add("Accept-Encoding", "gzip");

        using var response = await browser.SendAsync(request);

        forwarded.ShouldBe("gzip");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.ShouldContain("gzip");
    }

    [Theory]
    [InlineData("/api/v1/identity/token/issue", "application/json", "gzip", "gzip")]
    [InlineData("/api/v1/identity/token/issue", "application/json", "br", "junk")]
    [InlineData("/api/v1/identity/token/issue", null, null, "tokens")]
    [InlineData("/api/v1/identity/token/issue", "application/octet-stream", null, "tokens")]
    [InlineData("/api/v1/identity/token/issue", "text/plain", null, "tokens")]
    [InlineData("/api/v1/identity/token/issue", "application/json", null, "junk")]
    [InlineData("/api/v1/identity/impersonation/start", null, null, "tokens")]
    [InlineData("/api/v1/identity/impersonation/start", "text/plain", null, "tokens")]
    [InlineData("/api/v1/other/post", "application/json", "gzip", "gzip")]
    [InlineData("/api/v1/other/post", "text/plain", "gzip", "gzip")]
    [InlineData("/api/v1/identity/token/select", "application/json", "gzip", "gzip")]
    [InlineData("/api/v1/identity/token/select", "application/json", "br", "junk")]
    [InlineData("/api/v1/identity/token/switch", "application/json", "gzip", "gzip")]
    [InlineData("/api/v1/identity/token/switch", "application/json", "br", "junk")]
    [InlineData("/api/v1/other/post", "text/plain", null, "tokens")]
    [InlineData("/api/v1/other/post", null, null, "tokens")]
    [InlineData("/api/v1/other/post", "application/json", null, "broken-tokens")]
    [InlineData("/api/v1/other/post", "application/json", null, "array")]
    [InlineData("/api/v1/other/post", "application/json", null, "nested")]
    [InlineData("/api/v1/other/post", "application/json", null, "escaped")]
    [InlineData("/api/v1/other/post", "text/plain", null, "utf16")]
    [InlineData("/api/v1/identity/token/issue", "application/json", null, "nested")]
    [InlineData("/api/v1/identity/token/issue", "application/json", null, "duplicate")]
    [InlineData("/api/v1/other/post", "application/json", null, "duplicate")]
    public async Task UnreadableSuccessAnswer_Should_NeverReachTheBrowser(string path, string? contentType, string? encoding, string body)
    {
        var raw = Encoding.UTF8.GetBytes(TokenAnswer);
        var payload = body switch
        {
            "gzip" => Gzip(raw),
            "junk" => [1, 2, 3, 4],
            "broken-tokens" => "{\"accessToken\":\"secret-access\",".Select(c => (byte)c).ToArray(),
            "array" => Encoding.UTF8.GetBytes("[{\"accessToken\":\"secret-access\"}]"),
            "nested" => Encoding.UTF8.GetBytes("{\"data\":{\"accessToken\":\"secret-access\"}}"),
            "escaped" => Encoding.UTF8.GetBytes("[{\"\\u0061ccessToken\":\"secret-access\"}]"),
            "duplicate" => Encoding.UTF8.GetBytes("{\"a\":1,\"a\":2,\"accessToken\":\"secret-access\"}"),
            "utf16" => Encoding.Unicode.GetBytes(TokenAnswer),
            _ => raw,
        };
        var seen = new List<bool>();
        var api = new StubHandler(request =>
        {
            seen.Add(request.Headers.AcceptEncoding.Count == 0);
            return Answer(HttpStatusCode.OK, contentType, payload, encoding);
        });
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, path, "gzip, deflate, br");

        seen.ShouldBe([true]);
        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        response.Content.Headers.ContentEncoding.ShouldBeEmpty();
        Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()).ShouldNotContain("secret", Case.Insensitive);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\uFEFF{\"ok\":true}")]
    [InlineData("[1,2]")]
    [InlineData("{\"message\":\"your accessToken expired\",\"list\":[\"refreshToken\"]}")]
    public async Task PlainPost_Should_AnswerAsBefore_WhenItsJsonHoldsNoTokens(string json)
    {
        var api = new StubHandler(_ => Answer(HttpStatusCode.OK, "application/json", Encoding.UTF8.GetBytes(json)));
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, "/api/v1/other/post", "gzip");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain(json.TrimStart('\uFEFF'));
    }

    [Theory]
    [InlineData("/api/v1/identity/token/issue", HttpStatusCode.InternalServerError)]
    [InlineData("/api/v1/identity/token/issue", HttpStatusCode.BadRequest)]
    [InlineData("/api/v1/identity/impersonation/start", HttpStatusCode.Forbidden)]
    [InlineData("/api/v1/other/post", HttpStatusCode.BadRequest)]
    public async Task FailedAnswer_Should_GoOn_WithoutTokenFields(string path, HttpStatusCode status)
    {
        var api = new StubHandler(_ => Answer(status, "application/json", Encoding.UTF8.GetBytes("{\"title\":\"nope\",\"accessToken\":\"secret\",\"refreshToken\":\"secret\"}")));
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, path, null);

        response.StatusCode.ShouldBe(status);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        (await response.Content.ReadAsStringAsync()).ShouldBe("{\"title\":\"nope\"}");
    }

    [Theory]
    [InlineData("/api/v1/identity/token/issue", HttpStatusCode.BadRequest, "text/plain")]
    [InlineData("/api/v1/identity/token/issue", HttpStatusCode.InternalServerError, null)]
    [InlineData("/api/v1/identity/impersonation/start", HttpStatusCode.Forbidden, "text/plain")]
    public async Task FailedAnswerThatIsNotJson_OnATokenRoute_Should_NeverReachTheBrowser(string path, HttpStatusCode status, string? contentType)
    {
        var api = new StubHandler(_ => Answer(status, contentType, Encoding.UTF8.GetBytes(TokenAnswer)));
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, path, null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("secret");
    }

    [Theory]
    [InlineData("text/plain", "plain words")]
    [InlineData(null, "plain words")]
    [InlineData("application/json", "{\"ok\":")]
    [InlineData("application/octet-stream", "plain words")]
    public async Task PlainPost_Should_AnswerAsBefore_WhenItsBodyHasNoTokenFieldNames(string? contentType, string text)
    {
        var api = new StubHandler(_ => Answer(HttpStatusCode.OK, contentType, Encoding.UTF8.GetBytes(text)));
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, "/api/v1/other/post", "gzip");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldBe(text);
    }

    [Fact]
    public async Task FailedTokenRouteAnswer_Should_StayReadable_WithTheTokenNamedErrorKeyRemoved()
    {
        var json = "{\"title\":\"x\",\"errors\":{\"refreshToken\":[\"required\"],\"password\":[\"bad\"]}}";
        var api = new StubHandler(_ => Answer(HttpStatusCode.BadRequest, "application/problem+json", Encoding.UTF8.GetBytes(json)));
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, "/api/v1/identity/token/issue", null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldBe("{\"title\":\"x\",\"errors\":{\"password\":[\"bad\"]}}");
    }

    [Theory]
    [InlineData("application/octet-stream")]
    [InlineData("application/pdf")]
    [InlineData("application/json")]
    public async Task PlainPost_Should_StreamAnAnswerOverTheCap_Unchanged(string contentType)
    {
        var big = new byte[(2 * 1024 * 1024) + 5];
        System.Security.Cryptography.RandomNumberGenerator.Fill(big);
        Encoding.ASCII.GetBytes("accessToken").CopyTo(big, 100);
        var api = new StubHandler(_ => Answer(HttpStatusCode.OK, contentType, big));
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, "/api/v1/other/export", "gzip");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync()).SequenceEqual(big).ShouldBeTrue();
    }

    [Theory]
    [InlineData("/api/v1/identity/token/issue")]
    [InlineData("/api/v1/identity/impersonation/start")]
    public async Task TokenRouteAnswerOverTheCap_Should_NeverReachTheBrowser(string path)
    {
        var big = Encoding.UTF8.GetBytes("{\"padding\":\"" + new string('a', 2 * 1024 * 1024) + "\"}");
        var api = new StubHandler(_ => Answer(HttpStatusCode.OK, "application/json", big));
        await using var bff = await StartBffAsync("admin", api);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, path, null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Fact]
    public async Task Refusal_Should_LogAWarning_WithTheRouteKindAndEncoding_AndNoBody()
    {
        var logs = new CapturingLoggerProvider();
        var api = new StubHandler(_ => Answer(HttpStatusCode.OK, "application/json", Gzip(Encoding.UTF8.GetBytes(TokenAnswer)), "gzip"));
        await using var bff = await StartBffAsync("admin", api, logs);
        using var browser = bff.GetTestClient();

        using var response = await PostAsync(browser, "/api/v1/identity/token/issue", null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        var line = logs.Lines.Single(l => l.Category.EndsWith("BffTransformer", StringComparison.Ordinal));
        line.Level.ShouldBe(LogLevel.Warning);
        line.Message.ShouldContain("Token");
        line.Message.ShouldContain("gzip");
        line.Message.ShouldNotContain("secret");
        line.Message.ShouldNotContain("accessToken");
    }

    private sealed record LogLine(string Category, LogLevel Level, string Message);

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<LogLine> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturingLoggerProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (owner.Lines)
                {
                    owner.Lines.Add(new LogLine(category, logLevel, formatter(state, exception)));
                }
            }
        }
    }

    [Fact]
    public void TheApiChannel_Should_NeverDecompress_AndItsOwnCallsAskForIdentity()
    {
        var handler = (SocketsHttpHandler)BffApiChannel.DefaultHandler();
        using var channel = new BffApiChannel(handler, new Uri("http://localhost/"));

        handler.AutomaticDecompression.ShouldBe(DecompressionMethods.None);
        channel.Client.DefaultRequestHeaders.AcceptEncoding.ToString().ShouldBe("identity");
    }

    private static byte[] Gzip(byte[] raw)
    {
        using var encoded = new MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(encoded, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(raw);
        }

        return encoded.ToArray();
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string? contentType, byte[] body, string? encoding = null)
    {
        var answer = new HttpResponseMessage(status) { Content = new ByteArrayContent(body) };
        answer.Content.Headers.ContentType = contentType is null ? null : new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        if (encoding is not null)
        {
            answer.Content.Headers.ContentEncoding.Add(encoding);
        }

        return answer;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient browser, string path, string? acceptEncoding)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { }) };
        request.Headers.Add(BffDefaults.CsrfHeader, "1");
        if (acceptEncoding is not null)
        {
            request.Headers.Add("Accept-Encoding", acceptEncoding);
        }

        return await browser.SendAsync(request);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }

    private async Task<WebApplication> StartBffAsync(string app, HttpMessageHandler? api = null, ILoggerProvider? logs = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Bff:ApiBaseAddress"] = "http://localhost/";
        builder.Configuration["Bff:App"] = app;
        builder.Services.AddSingleton(new BffApiChannel(api ?? _factory.Server.CreateHandler(), new Uri("http://localhost/")));
        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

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
