using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using Serilog.Filters;
using Serilog.Formatting.Compact;
using Serilog.Formatting.Display;
using Serilog.Sinks.OpenTelemetry;

namespace Trislab.Framework.Web.Observability.Logging.Serilog;

public static class Extensions
{
    public static IHostApplicationBuilder AddTrislabLogging(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        // What the enrichers need: the HTTP enricher reads the current request through the accessor. The other
        // enrichers (trace id, redaction) and the console sink need nothing from the container.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton<HttpRequestContextEnricher>();

        // Resolve OTLP log export once (env-var/config), so the sink is only added when an endpoint is available.
        var otlp = ResolveOtlpLogExport(builder);

        // The platform's contract (ADR-017): PLATFORM_ENVIRONMENT and PLATFORM_STAMP name where the app runs, and the
        // platform runs it only with the first set. Without it the run is local and readable.
        var platformEnvironment = builder.Configuration[LogContract.EnvironmentVariable];
        var json = !string.IsNullOrWhiteSpace(platformEnvironment);
        var environment = json ? platformEnvironment!.Trim() : LogContract.LocalEnvironment;
        var stamp = string.IsNullOrWhiteSpace(builder.Configuration[LogContract.StampVariable])
            ? null
            : builder.Configuration[LogContract.StampVariable]!.Trim();

        builder.Services.AddSerilog((context, logger) =>
        {
            var httpEnricher = context.GetRequiredService<HttpRequestContextEnricher>();
            logger.ReadFrom.Configuration(builder.Configuration);
            logger.Enrich.With(httpEnricher);
            logger.Enrich.With<TraceIdEnricher>();
            logger.Enrich.WithProperty(LogContract.Environment, environment);
            if (stamp is not null)
            {
                logger.Enrich.WithProperty(LogContract.Stamp, stamp);
            }

            // The console is the framework's, not the host's configuration: JSON lines where the platform runs the
            // app, text on a developer's machine. A host that still lists a Console sink under Serilog:WriteTo
            // writes every line twice; remove it.
            logger.WriteTo.Console(
                formatter: json
                    ? new RedactingFormatter(new RenderedCompactJsonFormatter())
                    : new RedactingFormatter(new MessageTemplateTextFormatter(
                        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")),
                restrictedToMinimumLevel: LogEventLevel.Information);
            // Last: the redaction sees every property the other enrichers and the LogContext added.
            logger.Enrich.With<RedactionEnricher>();
            logger
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Error)
                .MinimumLevel.Override("Hangfire", LogEventLevel.Warning)
                .MinimumLevel.Override("Finbuckle.MultiTenant", LogEventLevel.Warning)
                .Filter.ByExcluding(Matching.FromSource("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware"));

            // Ship structured logs over OTLP (e.g. the .NET Aspire dashboard / compose collector) when an endpoint is
            // available. Serilog owns the logging pipeline and does NOT forward to other ILogger providers, so the
            // OpenTelemetry SDK's log exporter can't see these events — we export from inside Serilog instead. Mirrors
            // the traces/metrics auto-detect in AddTrislabOpenTelemetry: an injected OTEL_EXPORTER_OTLP_ENDPOINT (Aspire)
            // wins, otherwise the configured exporter endpoint is used when Exporter.Otlp.Enabled is true.
            if (otlp is not null)
            {
                // The OTLP sink sits behind a wrapper that redacts an exception's text (the properties are redacted
                // by the enricher), so a remote collector never gets an address or a token either.
                var export = new LoggerConfiguration().MinimumLevel.Verbose();
                export.WriteTo.OpenTelemetry(sink =>
                {
                    sink.Endpoint = otlp.Endpoint;
                    sink.Protocol = otlp.Protocol;
                    // service.name must match the traces/metrics resource (AddTrislabOpenTelemetry resolves the same
                    // OTEL_SERVICE_NAME ?? ApplicationName) so the dashboard groups logs under the same resource as
                    // the spans they belong to — and adopts the orchestrator's resource name (e.g. Aspire's
                    // "tl-starter-api") rather than the entry-assembly name, which would list the process twice.
                    sink.ResourceAttributes = new Dictionary<string, object>
                    {
                        ["service.name"] = Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME")
                            ?? builder.Environment.ApplicationName
                    };
                    // Aspire's OTLP receiver requires the injected x-otlp-api-key header. The OTel SDK reads
                    // OTEL_EXPORTER_OTLP_HEADERS automatically for traces/metrics; this sink does not, so pass it through.
                    if (otlp.Headers.Count > 0)
                    {
                        sink.Headers = otlp.Headers;
                    }
                });
                logger.WriteTo.Sink(new ExceptionRedactingSink(export.CreateLogger()));
            }
        });
        return builder;
    }

    private sealed record OtlpLogExport(string Endpoint, OtlpProtocol Protocol, IDictionary<string, string> Headers);

    private static OtlpLogExport? ResolveOtlpLogExport(IHostApplicationBuilder builder)
    {
        // Honor the global OpenTelemetry switch, matching the traces/metrics gate.
        if (!builder.Configuration.GetValue("OpenTelemetryOptions:Enabled", true))
        {
            return null;
        }

        var envEndpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");

        string? endpoint;
        string? protocolRaw;
        if (!string.IsNullOrWhiteSpace(envEndpoint))
        {
            // An injected endpoint (Aspire / collector) takes precedence and exports even if config has Otlp disabled.
            endpoint = envEndpoint;
            protocolRaw = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_PROTOCOL");
        }
        else if (builder.Configuration.GetValue("OpenTelemetryOptions:Exporter:Otlp:Enabled", false))
        {
            endpoint = builder.Configuration["OpenTelemetryOptions:Exporter:Otlp:Endpoint"];
            protocolRaw = builder.Configuration["OpenTelemetryOptions:Exporter:Otlp:Protocol"];
        }
        else
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return null;
        }

        var protocol = protocolRaw?.Trim().ToLowerInvariant() switch
        {
            "http/protobuf" => OtlpProtocol.HttpProtobuf,
            _ => OtlpProtocol.Grpc
        };

        // gRPC uses the base endpoint as-is; for HTTP the Serilog sink expects the full signal path.
        if (protocol == OtlpProtocol.HttpProtobuf &&
            !endpoint.Contains("/v1/logs", StringComparison.OrdinalIgnoreCase))
        {
            endpoint = $"{endpoint.TrimEnd('/')}/v1/logs";
        }

        var headers = ParseOtlpHeaders(Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_HEADERS"));
        return new OtlpLogExport(endpoint, protocol, headers);
    }

    // Parses the comma-separated key/value form used by OTEL_EXPORTER_OTLP_HEADERS.
    private static Dictionary<string, string> ParseOtlpHeaders(string? raw)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return headers;
        }

        foreach (var pair in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var idx = pair.IndexOf('=', StringComparison.Ordinal);
            if (idx <= 0)
            {
                continue;
            }

            var key = pair[..idx].Trim();
            if (key.Length > 0)
            {
                headers[key] = pair[(idx + 1)..].Trim();
            }
        }

        return headers;
    }
}
