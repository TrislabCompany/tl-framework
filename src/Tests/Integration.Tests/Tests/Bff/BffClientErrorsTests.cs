using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using Trislab.Framework.Bff;

namespace Integration.Tests.Tests.Bff;

/// <summary>
/// ADR-017: the front end reports its errors to the BFF (<c>POST /bff/client-errors</c>), which logs them. The endpoint
/// needs the CSRF header, a small JSON body and a rate limit, and a report never puts an e-mail address, a query
/// string or a forged line into the log. These tests run a BFF alone in memory (no API behind it).
/// </summary>
public sealed class BffClientErrorsTests : IAsyncLifetime
{
    private const string Path = "/bff/client-errors";

    private readonly CapturingLoggerProvider _logs = new();
    private WebApplication _bff = default!;
    private HttpClient _browser = default!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Bff:ApiBaseAddress"] = "http://localhost/";
        builder.Configuration["Bff:App"] = "dashboard";
        builder.Configuration["Bff:ClientErrors:MaxBodyBytes"] = "4096";
        builder.Configuration["Bff:ClientErrors:PerClientPerMinute"] = "3";
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(_logs);
        builder.Services.AddTrislabBff(builder.Configuration);

        _bff = builder.Build();
        _bff.MapTrislabBff();
        await _bff.StartAsync();
        _browser = _bff.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        _browser.Dispose();
        await _bff.DisposeAsync();
        _logs.Dispose();
    }

    [Fact]
    public async Task Report_Should_BeLoggedOnce_WithTheAppAndNoPersonalData()
    {
        using var request = Report(new
        {
            message = "Cannot read properties of undefined for jan.skof@example.com",
            stack = "Error: boom\n    at Page (page.js:1:1) for jan.skof@example.com",
            source = "error-boundary",
            route = "/invoices/42?token=secret123#frag",
            componentStack = "at https://dev:pw-9z@cdn.test/app.js:1:1",
            appVersion = "1.2.3",
        });

        using var response = await _browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var line = _logs.Lines.Single(l => l.Contains("Front-end error", StringComparison.Ordinal));
        line.ShouldContain("app dashboard");
        line.ShouldContain("error-boundary");
        line.ShouldContain("/invoices/42");
        line.ShouldContain("1.2.3");
        line.ShouldNotContain("jan.skof", Case.Insensitive);
        line.ShouldNotContain("example.com", Case.Insensitive);
        line.ShouldNotContain("secret123");
        line.ShouldNotContain("pw-9z");
        line.ShouldNotContain("frag");
    }

    [Fact]
    public async Task Report_Should_NeedNoSignIn()
    {
        // A page that fails before the user signs in is worth knowing about: no session cookie is needed.
        using var request = Report(new { message = "Sign-in page crashed" });

        using var response = await _browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Report_Should_NeedTheCsrfHeader()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = JsonContent.Create(new { message = "boom" }),
        };

        using var response = await _browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        _logs.Lines.ShouldNotContain(l => l.Contains("Front-end error", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Report_Should_BeRefused_WhenTooLarge()
    {
        using var request = Report(new { message = "boom", stack = new string('x', 6000) });

        using var response = await _browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        _logs.Lines.ShouldNotContain(l => l.Contains("Front-end error", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Report_Should_BeRefused_WhenTooLargeWithoutAContentLength()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = new ChunkedContent(new string('x', 6000)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add(BffDefaults.CsrfHeader, "1");

        using var response = await _browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Report_Should_BeRefused_WhenNotJsonOrWithoutAMessage()
    {
        using var notJson = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = new StringContent("boom", Encoding.UTF8, "text/plain"),
        };
        notJson.Headers.Add(BffDefaults.CsrfHeader, "1");
        (await _browser.SendAsync(notJson)).StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);

        using var noMessage = Report(new { stack = "no message here" });
        (await _browser.SendAsync(noMessage)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Report_Should_RedactBeforeCutting_AndKeepAStackOnOneLine()
    {
        // The address straddles the 1000-character cut of the message; the stack has line breaks and a token.
        var message = new string('a', 985) + " jan.skof@example.com tail";
        using var request = Report(new { message, stack = "Error\n  at A (a.js?token=abc123)\n[12:00:00 ERR] fake" });

        using var response = await _browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var line = _logs.Lines.Single(l => l.Contains("Front-end error", StringComparison.Ordinal));
        line.ShouldNotContain("jan.skof", Case.Insensitive);
        line.ShouldNotContain("@");
        line.ShouldNotContain("abc123");
        line.ShouldNotContain("\n");
    }

    [Fact]
    public async Task Report_Should_NotBeAbleToForgeALogLine()
    {
        using var request = Report(new { message = "first\r\n2026-01-01 [ERR] forged line", source = "<script>" });

        using var response = await _browser.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var line = _logs.Lines.Single(l => l.Contains("Front-end error", StringComparison.Ordinal));
        line.ShouldNotContain("\n");
        line.ShouldContain("(other)");
    }

    [Fact]
    public async Task Report_Should_BeRateLimited_PerClient()
    {
        for (var i = 0; i < 3; i++)
        {
            using var ok = Report(new { message = "boom" });
            (await _browser.SendAsync(ok)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var limited = Report(new { message = "boom" });
        using var response = await _browser.SendAsync(limited);

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter.ShouldNotBeNull();
    }

    private static HttpRequestMessage Report(object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(body) };
        request.Headers.Add(BffDefaults.CsrfHeader, "1");
        return request;
    }

    // A body without a Content-Length, so the endpoint's own read limit is what refuses it.
    private sealed class ChunkedContent(string text) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            var bytes = Encoding.UTF8.GetBytes("{\"message\":\"" + text + "\"}");
            return stream.WriteAsync(bytes, 0, bytes.Length);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return _lines.ToArray();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (owner._lines)
                {
                    owner._lines.Add(formatter(state, exception));
                }
            }
        }
    }
}
