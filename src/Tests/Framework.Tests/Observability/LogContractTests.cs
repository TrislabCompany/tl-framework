using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Trislab.Framework.Web.Observability.Logging.Serilog;

#pragma warning disable CA1873 // the arguments are constants in a test

namespace Framework.Tests.Observability;

/// <summary>
/// ADR-017: in a deployed environment the console writes JSON lines with the environment and the stamp, the trace id, and
/// no personal data. The console is process-wide, so these tests never run together with another that writes to it.
/// </summary>
[Collection("Console")]
public sealed class LogContractTests
{
    [Fact]
    public void DeployedLine_Should_BeJson_WithEnvironmentStampAndTraceId()
    {
        var lines = Log(
            new Dictionary<string, string?> { ["PLATFORM_ENVIRONMENT"] = "sandbox", ["PLATFORM_STAMP"] = "stamp-1" },
            logger => logger.LogInformation("Cleaned up {Count} sessions for tenant {TenantId}", 3, "acme"),
            withActivity: true);

        var line = lines.Single(l => l.Contains("Cleaned up", StringComparison.Ordinal));
        using var json = JsonDocument.Parse(line);
        var root = json.RootElement;
        root.GetProperty("Environment").GetString().ShouldBe("sandbox");
        root.GetProperty("Stamp").GetString().ShouldBe("stamp-1");
        root.GetProperty("TenantId").GetString().ShouldBe("acme");
        root.GetProperty("@t").GetString().ShouldNotBeNull();
        root.GetProperty("@m").GetString()!.ShouldContain("Cleaned up 3 sessions");
        root.GetProperty("TraceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void DeployedLine_Should_LeaveOutTheStamp_WhenThePlatformSetsNone()
    {
        var lines = Log(
            new Dictionary<string, string?> { ["PLATFORM_ENVIRONMENT"] = "production" },
            logger => logger.LogInformation("Started"));

        using var json = JsonDocument.Parse(lines.Single(l => l.Contains("Started", StringComparison.Ordinal)));
        json.RootElement.GetProperty("Environment").GetString().ShouldBe("production");
        json.RootElement.TryGetProperty("Stamp", out _).ShouldBeFalse();
    }

    [Fact]
    public void LocalLine_Should_BeReadableText_NotJson()
    {
        var lines = Log(new Dictionary<string, string?>(), logger => logger.LogInformation("Started locally"));

        var line = lines.Single(l => l.Contains("Started locally", StringComparison.Ordinal));
        line.TrimStart().ShouldNotStartWith("{");
    }

    [Theory]
    [InlineData("PLATFORM_ENVIRONMENT", "sandbox")]
    [InlineData("", "")]
    public void Line_Should_NeverHoldAnEmailAddress(string key, string value)
    {
        var settings = new Dictionary<string, string?>();
        if (key.Length > 0)
        {
            settings[key] = value;
        }

        var lines = Log(settings, logger =>
        {
            // The e-mail in a value, in a property named like one, in a nested object and in an exception.
            logger.LogInformation("Invitation for {Recipient} sent", "jan.skof@example.com");
            logger.LogInformation("Signed in {Email} {Contact}", "jan.skof@example.com", new { Mail = "jan.skof@example.com", Phone = "+386 40 123 456" });
            logger.LogError(new InvalidOperationException("Cannot send to jan.skof@example.com"), "Send failed for {UserId}", "u1");
            logger.LogInformation("Connected from {IpAddress}", "203.0.113.7");
            logger.LogInformation("Called {Url}", new Uri("https://x.test/a?email=jan.skof@example.com"));
            logger.LogInformation("Header {ApiKey} {Client-Secret}", "k1", "s1");
        });

        string.Join("\n", lines).ShouldNotContain("jan.skof", Case.Insensitive);
        string.Join("\n", lines).ShouldNotContain("example.com", Case.Insensitive);
        string.Join("\n", lines).ShouldNotContain("203.0.113.7");
        string.Join("\n", lines).ShouldNotContain("pw-9z");
        string.Join("\n", lines).ShouldContain("u1");
    }

    [Fact]
    public void Line_Should_KeepTheIdsItIsGiven()
    {
        var lines = Log(
            new Dictionary<string, string?> { ["PLATFORM_ENVIRONMENT"] = "sandbox" },
            logger => logger.LogInformation("Invoice {InvoiceId} issued for {TenantId}", "inv-1", "acme"));

        var line = lines.Single(l => l.Contains("issued", StringComparison.Ordinal));
        line.ShouldContain("inv-1");
        line.ShouldContain("acme");
    }

    [Fact]
    public void AddTrislabLogging_Should_NeedNoOtherRegistration_AndLogInsideARequest()
    {
        var original = Console.Out;
        using var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            // Only AddTrislabLogging: no AddHttpContextAccessor, no other framework registration.
            var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["PLATFORM_ENVIRONMENT"] = "sandbox" });
            builder.AddTrislabLogging();

            using var host = builder.Build();
            var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            context.Request.Method = "GET";
            context.Request.Path = "/invoices/42";
            host.Services.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext = context;

            host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Tests").LogInformation("Inside a request");
        }
        finally
        {
            Console.SetOut(original);
        }

        var line = captured.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Single(l => l.Contains("Inside a request", StringComparison.Ordinal));
        using var json = JsonDocument.Parse(line);
        json.RootElement.GetProperty("RequestPath").GetString().ShouldBe("/invoices/42");
    }

    private static List<string> Log(Dictionary<string, string?> settings, Action<ILogger> write, bool withActivity = false)
    {
        var original = Console.Out;
        using var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
            builder.Configuration.AddInMemoryCollection(settings);
            builder.AddTrislabLogging();

            using (var host = builder.Build())
            {
                var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Tests");
                using var activity = withActivity ? new Activity("test") : null;
                activity?.Start();
                write(logger);
            }
        }
        finally
        {
            Console.SetOut(original);
        }

        return captured.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
}
