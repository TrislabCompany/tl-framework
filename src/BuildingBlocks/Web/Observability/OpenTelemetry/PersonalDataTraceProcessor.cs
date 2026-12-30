using System.Diagnostics;
using OpenTelemetry;
using Trislab.Framework.Core.Common;

namespace Trislab.Framework.Web.Observability.OpenTelemetry;

/// <summary>
/// The redaction policy (ADR-017) for spans, applied as a span ends and before any exporter sees it: the client's address
/// is dropped, a query string keeps its parameter names and loses its values, a fragment is cut, a tag named like
/// personal data is dropped, and an e-mail address, bearer token or JWT inside any text tag is replaced. Covers the
/// ASP.NET Core and HttpClient instrumentation, a module's own tags and the status description. Span events
/// (<c>exception.message</c> of <c>RecordException</c>) are immutable and not covered: leave <c>RecordException</c> off.
/// </summary>
public sealed class PersonalDataTraceProcessor : BaseProcessor<Activity>
{
    private static readonly HashSet<string> DroppedTags = new(StringComparer.Ordinal)
    {
        "client.address", "client.port", "network.peer.address", "network.peer.port", "http.client_ip", "net.peer.ip", "net.sock.peer.addr",
    };

    private static readonly HashSet<string> QueryTags = new(StringComparer.Ordinal) { "url.query", "http.query" };

    private static readonly HashSet<string> UrlTags = new(StringComparer.Ordinal) { "url.full", "http.url", "http.target", "url.path" };

    /// <inheritdoc />
    public override void OnEnd(Activity data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.StatusDescription is { Length: > 0 } status)
        {
            data.SetStatus(data.Status, PersonalDataRedactor.RedactText(status));
        }

        foreach (var (key, value) in data.TagObjects.ToArray())
        {
            if (DroppedTags.Contains(key) || PersonalDataRedactor.IsPersonalName(key))
            {
                data.SetTag(key, null);
                continue;
            }

            if (value is IEnumerable<string> many)
            {
                // A captured header or another list of texts.
                var items = many.Select(item => PersonalDataRedactor.RedactText(item) ?? string.Empty).ToArray();
                if (!items.SequenceEqual(many))
                {
                    data.SetTag(key, items);
                }

                continue;
            }

            if (value is not string text)
            {
                continue;
            }

            string? redacted;
            if (QueryTags.Contains(key))
            {
                redacted = PersonalDataRedactor.RedactQueryString(text);
            }
            else if (UrlTags.Contains(key))
            {
                redacted = PersonalDataRedactor.RedactAddress(text);
            }
            else
            {
                redacted = PersonalDataRedactor.RedactText(text);
            }

            if (!string.Equals(redacted, text, StringComparison.Ordinal))
            {
                data.SetTag(key, redacted);
            }
        }
    }
}
