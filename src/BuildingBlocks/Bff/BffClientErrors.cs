using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Trislab.Framework.Core.Common;

namespace Trislab.Framework.Bff;

/// <summary>
/// Takes the front end's errors (<c>POST /bff/client-errors</c>, ADR-017) and writes them to the log: the browser never
/// reaches a log store. A report is JSON with <c>message</c> (required) and optionally <c>stack</c>,
/// <c>componentStack</c>, <c>source</c>, <c>route</c> and <c>appVersion</c>; every text is cut to a fixed length,
/// stripped of query strings and e-mail addresses (the redaction policy), and logged as one structured line.
/// </summary>
public sealed partial class BffClientErrors : IDisposable
{
    internal const string Route = "/bff/client-errors";

    private const int MessageLength = 1000;
    private const int StackLength = 4000;
    private const int RouteLength = 200;
    private const int VersionLength = 50;

    private static readonly HashSet<string> Sources = new(StringComparer.Ordinal)
    {
        "error-boundary", "window-error", "unhandled-rejection", "api-call", "other",
    };

    private readonly ILogger<BffClientErrors> _logger;
    private readonly BffOptions _options;
    private readonly PartitionedRateLimiter<HttpContext> _limiter;

    public BffClientErrors(ILogger<BffClientErrors> logger, IOptions<BffOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger;
        _options = options.Value;
        var o = _options.ClientErrors;
        _limiter = PartitionedRateLimiter.CreateChained(
            PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    // The address only keys the in-memory window; it is never logged.
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = o.PerClientPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })),
            PartitionedRateLimiter.Create<HttpContext, string>(_ =>
                RateLimitPartition.GetFixedWindowLimiter(
                    "all",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = o.TotalPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
    }

    public async Task<IResult> HandleAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!BffExtensions.HasCsrfHeader(context))
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The X-CSRF header is missing.");
        }

        using var lease = _limiter.AttemptAcquire(context);
        if (!lease.IsAcquired)
        {
            context.Response.Headers.RetryAfter = "60";
            return Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many error reports. Try again later.");
        }

        var request = context.Request;
        if (request.ContentType is null || !request.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var max = _options.ClientErrors.MaxBodyBytes;
        if (request.ContentLength > max)
        {
            return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "The error report is too large.");
        }

        var body = await ReadLimitedAsync(request.Body, max, context.RequestAborted).ConfigureAwait(false);
        if (body is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "The error report is too large.");
        }

        if (!TryParse(body, out var report))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The error report needs a message.");
        }

        LogReport(_options.App ?? "unknown", report.Source, report.RoutePath, report.AppVersion, report.Message, report.Stack, report.ComponentStack);
        return Results.NoContent();
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Front-end error in app {App} ({Source}) on {Route} at version {AppVersion}: {Message} {Stack} {ComponentStack}")]
    private partial void LogReport(string app, string source, string route, string appVersion, string message, string stack, string componentStack);

    private static async Task<byte[]?> ReadLimitedAsync(Stream stream, int max, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > max)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), ct).ConfigureAwait(false);
        }

        return buffer.ToArray();
    }

    private static bool TryParse(byte[] body, out Report report)
    {
        report = default;
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 4 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var root = document.RootElement;
            var message = Text(root, "message", MessageLength, singleLine: true);
            if (message.Length == 0)
            {
                return false;
            }

            var source = Text(root, "source", 30, singleLine: true);
            report = new Report(
                message,
                Text(root, "stack", StackLength, singleLine: false),
                Text(root, "componentStack", StackLength, singleLine: false),
                Sources.Contains(source) ? source : "other",
                PathOnly(Text(root, "route", RouteLength, singleLine: true)),
                Text(root, "appVersion", VersionLength, singleLine: true));
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // A text field: cut to its length, an e-mail address replaced, and for a one-line field no line break, so a report
    // can never forge a log line.
    private static string Text(JsonElement root, string name, int length, bool singleLine)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return string.Empty;
        }

        // Redact first, then cut: a cut could leave half an address that the pattern no longer recognises. Every field
        // is one line (a stack's line breaks become " | "), so a report can't start a line of its own in a text log.
        var text = PersonalDataRedactor.RedactText(element.GetString() ?? string.Empty) ?? string.Empty;
        text = singleLine ? text.ReplaceLineEndings(" ") : text.ReplaceLineEndings(" | ");
        if (text.Length > length)
        {
            var end = char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;
            text = text[..end];
        }

        return text.Trim();
    }

    // The route without its query string and fragment: they may hold a token or an e-mail address.
    private static string PathOnly(string route)
    {
        var end = route.IndexOfAny(['?', '#']);
        return end >= 0 ? route[..end] : route;
    }

    public void Dispose() => _limiter.Dispose();

    private readonly record struct Report(string Message, string Stack, string ComponentStack, string Source, string RoutePath, string AppVersion);
}
