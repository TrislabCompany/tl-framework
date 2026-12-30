using System.Diagnostics;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Trislab.Framework.Web.Observability.Logging.Serilog;
using Trislab.Framework.Web.Observability.OpenTelemetry;

namespace Framework.Tests.Observability;

/// <summary>ADR-017: a span and the OTLP log export never carry an address, an e-mail or a secret.</summary>
public sealed class TelemetryRedactionTests
{
    [Fact]
    public void Span_Should_LoseTheClientAddress_AndTheValuesOfItsQuery()
    {
        using var activity = new Activity("GET /users");
        activity.SetTag("client.address", "203.0.113.7");
        activity.SetTag("network.peer.address", "203.0.113.7");
        activity.SetTag("url.query", "?email=jan.skof@example.com&token=abc123&page=2");
        activity.SetTag("url.full", "https://api.test/users/jan.skof@example.com?token=abc123#frag");
        activity.SetTag("http.target", "/users/jan.skof@example.com");
        activity.SetTag("http.url", "https://user:pw@api.test/x?a=1");
        activity.SetTag("user.email", "jan.skof@example.com");
        activity.SetTag("note", "sent to jan.skof@example.com with Bearer abc.def.ghi");
        activity.SetTag("http.status_code", 200);

        using var processor = new PersonalDataTraceProcessor();
        processor.OnEnd(activity);

        var tags = activity.TagObjects.ToDictionary(t => t.Key, t => t.Value);
        tags.ShouldNotContainKey("client.address");
        tags.ShouldNotContainKey("network.peer.address");
        tags.ShouldNotContainKey("user.email");
        tags["url.query"].ShouldBe("?email=[redacted]&token=[redacted]&page=[redacted]");
        tags["url.full"].ShouldBe("https://api.test/users/[email]?token=[redacted]");
        tags["http.target"].ShouldBe("/users/[email]");
        tags["http.url"].ShouldBe("https://[redacted]@api.test/x?a=[redacted]");
        tags["note"]!.ToString()!.ShouldNotContain("jan.skof");
        tags["note"]!.ToString()!.ShouldNotContain("abc.def.ghi");
        tags["http.status_code"].ShouldBe(200);
    }

    [Fact]
    public void Span_Should_RedactAListOfTexts_AndTheStatusDescription()
    {
        using var activity = new Activity("GET /x");
        activity.SetTag("http.request.header.x-note", new[] { "a", "jan.skof@example.com" });
        activity.SetStatus(ActivityStatusCode.Error, "failed for jan.skof@example.com");

        using var processor = new PersonalDataTraceProcessor();
        processor.OnEnd(activity);

        ((string[])activity.TagObjects.Single(t => t.Key == "http.request.header.x-note").Value!).ShouldBe(["a", "[email]"]);
        activity.StatusDescription.ShouldBe("failed for [email]");
    }

    [Theory]
    [InlineData("?", "?")]
    [InlineData("a", "a=[redacted]")]
    [InlineData("a=b=c&&d=1", "a=[redacted]&d=[redacted]")]
    [InlineData("jan.skof@example.com=1", "[email]=[redacted]")]
    public void Query_Should_KeepOnlyTheNames(string query, string expected) =>
        Trislab.Framework.Core.Common.PersonalDataRedactor.RedactQueryString(query).ShouldBe(expected == "?" ? "?" : expected);

    [Fact]
    public void OtlpLog_Should_LoseTheEmailAndTokenInAnExceptionsText()
    {
        var captured = new List<LogEvent>();
        using var inner = new LoggerConfiguration().WriteTo.Sink(new Capture(captured)).CreateLogger();
        using var sink = new ExceptionRedactingSink(inner);
        var exception = new InvalidOperationException("Cannot send to jan.skof@example.com");
        var template = new Serilog.Parsing.MessageTemplateParser().Parse("Failed");

        sink.Emit(new LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Error, exception, template, []));
        sink.Emit(new LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Error, new InvalidOperationException("clean"), template, []));

        captured.Count.ShouldBe(2);
        captured[0].Exception!.ToString().ShouldNotContain("jan.skof");
        captured[0].Exception!.Message.ShouldNotContain("jan.skof");
        captured[0].Exception!.ToString().ShouldContain("[email]");
        captured[0].Exception!.Message.ShouldStartWith("System.InvalidOperationException: ");
        captured[0].Properties["exception.original_type"].ToString().ShouldContain("System.InvalidOperationException");
        captured[1].Exception!.Message.ShouldBe("clean");
    }

    private sealed class Capture(List<LogEvent> events) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => events.Add(logEvent);
    }
}
