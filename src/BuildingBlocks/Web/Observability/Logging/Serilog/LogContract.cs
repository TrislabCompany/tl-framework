using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;
using Trislab.Framework.Core.Common;

namespace Trislab.Framework.Web.Observability.Logging.Serilog;

/// <summary>
/// The log contract of ADR-017. Every line carries these properties; the console writes them as JSON lines when the
/// platform runs the app (<c>PLATFORM_ENVIRONMENT</c> is set), and as readable text on a developer's machine.
/// </summary>
public static class LogContract
{
    /// <summary>The platform's environment (<c>PLATFORM_ENVIRONMENT</c>); <see cref="LocalEnvironment"/> when it is not set.</summary>
    public const string Environment = "Environment";

    /// <summary>The platform's stamp (<c>PLATFORM_STAMP</c>); left out when it is not set.</summary>
    public const string Stamp = "Stamp";

    /// <summary>The tenant of the signed-in user, when there is one.</summary>
    public const string Tenant = "Tenant";

    /// <summary>The user's id, never the e-mail, when there is a signed-in user.</summary>
    public const string UserId = "UserId";

    /// <summary>The W3C trace id; a user quotes it to support.</summary>
    public const string TraceId = "TraceId";

    /// <summary>The environment name of a run the platform did not start.</summary>
    public const string LocalEnvironment = "local";

    /// <summary>The platform's environment variable names.</summary>
    public const string EnvironmentVariable = "PLATFORM_ENVIRONMENT";

    /// <summary>The platform's stamp variable name.</summary>
    public const string StampVariable = "PLATFORM_STAMP";
}

/// <summary>Adds the trace id to every line, also outside a request (a job, an outbox message).</summary>
internal sealed class TraceIdEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(propertyFactory);

        if (logEvent.TraceId is { } traceId)
        {
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(LogContract.TraceId, traceId.ToHexString()));
        }
    }
}

/// <summary>
/// The redaction policy (<see cref="PersonalDataRedactor"/>) as the last enricher: a property named like personal data
/// loses its value, and an e-mail address inside any text value is replaced. It runs last, so it also covers what
/// the other enrichers and <c>LogContext</c> added.
/// </summary>
internal sealed class RedactionEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(propertyFactory);

        foreach (var (name, value) in logEvent.Properties.ToArray())
        {
            var redacted = Redact(name, value);
            if (!ReferenceEquals(redacted, value))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, redacted));
            }
        }
    }

    internal static LogEventPropertyValue Redact(string name, LogEventPropertyValue value)
    {
        if (PersonalDataRedactor.IsPersonalName(name))
        {
            return new ScalarValue(PersonalDataRedactor.Redacted);
        }

        switch (value)
        {
            case ScalarValue { Value: string text } when PersonalDataRedactor.RedactText(text) is { } redactedText && !ReferenceEquals(redactedText, text) && redactedText != text:
                return new ScalarValue(redactedText);
            case ScalarValue { Value: Uri or System.Net.IPAddress } scalar
                when PersonalDataRedactor.RedactText(scalar.Value.ToString()) is { } redactedValue && redactedValue != scalar.Value.ToString():
                return new ScalarValue(redactedValue);
            case StructureValue structure:
            {
                var changed = false;
                var members = new List<LogEventProperty>(structure.Properties.Count);
                foreach (var member in structure.Properties)
                {
                    var redacted = Redact(member.Name, member.Value);
                    changed |= !ReferenceEquals(redacted, member.Value);
                    members.Add(ReferenceEquals(redacted, member.Value) ? member : new LogEventProperty(member.Name, redacted));
                }

                return changed ? new StructureValue(members, structure.TypeTag) : value;
            }

            case SequenceValue sequence:
            {
                var changed = false;
                var items = new List<LogEventPropertyValue>(sequence.Elements.Count);
                foreach (var item in sequence.Elements)
                {
                    var redacted = Redact(string.Empty, item);
                    changed |= !ReferenceEquals(redacted, item);
                    items.Add(redacted);
                }

                return changed ? new SequenceValue(items) : value;
            }

            case DictionaryValue dictionary:
            {
                var changed = false;
                var items = new List<KeyValuePair<ScalarValue, LogEventPropertyValue>>(dictionary.Elements.Count);
                foreach (var (key, item) in dictionary.Elements)
                {
                    var redacted = Redact(key.Value?.ToString() ?? string.Empty, item);
                    changed |= !ReferenceEquals(redacted, item);
                    items.Add(new KeyValuePair<ScalarValue, LogEventPropertyValue>(key, redacted));
                }

                return changed ? new DictionaryValue(items) : value;
            }

            default:
                return value;
        }
    }
}

/// <summary>
/// Wraps a sink (the OTLP log export) and replaces an exception whose text holds an e-mail address, a token or another
/// secret with one that carries the redacted text; the properties are redacted by <see cref="RedactionEnricher"/>.
/// </summary>
internal sealed class ExceptionRedactingSink(global::Serilog.Core.Logger inner) : ILogEventSink, IDisposable
{
    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);

        var exception = logEvent.Exception;
        if (exception is not null)
        {
            var text = exception.ToString();
            var redacted = PersonalDataRedactor.RedactText(text);
            if (!string.Equals(text, redacted, StringComparison.Ordinal))
            {
                // The original type stays: in the message's prefix and in this property, so errors still group by type.
                var properties = logEvent.Properties.Select(p => new LogEventProperty(p.Key, p.Value))
                    .Append(new LogEventProperty("exception.original_type", new ScalarValue(exception.GetType().FullName)));
                var wrapped = new RedactedException(exception.GetType().FullName ?? "Exception", PersonalDataRedactor.RedactText(exception.Message) ?? string.Empty, redacted!);
                logEvent = logEvent.TraceId is { } traceId && logEvent.SpanId is { } spanId
                    ? new LogEvent(logEvent.Timestamp, logEvent.Level, wrapped, logEvent.MessageTemplate, properties, traceId, spanId)
                    : new LogEvent(logEvent.Timestamp, logEvent.Level, wrapped, logEvent.MessageTemplate, properties);
            }
        }

        inner.Write(logEvent);
    }

    public void Dispose() => inner.Dispose();
}

#pragma warning disable CA1032, CA1064, S3871 // Never thrown: only handed to a log sink in place of the original.
/// <summary>An exception as the redaction left it: the original's type and redacted message and text.</summary>
internal sealed class RedactedException(string typeName, string message, string text) : Exception($"{typeName}: {message}")
{
    public override string ToString() => text;
}
#pragma warning restore CA1032, CA1064, S3871

/// <summary>
/// Wraps the console's formatter and replaces an e-mail address in the whole line, which also covers an exception's
/// message and stack trace that a property check cannot reach. This is what the platform collects.
/// </summary>
internal sealed class RedactingFormatter(ITextFormatter inner) : ITextFormatter
{
    public void Format(LogEvent logEvent, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(output);

        using var buffer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        inner.Format(logEvent, buffer);
        output.Write(PersonalDataRedactor.RedactText(buffer.ToString()));
    }
}
