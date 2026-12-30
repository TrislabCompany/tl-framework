using System.Text.RegularExpressions;

namespace Trislab.Framework.Core.Common;

/// <summary>
/// The redaction policy of ADR-017: a log line, a metric or a trace never holds an e-mail address, a name, a phone number
/// or an IP address. Two checks: a <b>property name</b> that says it is personal data (<c>Email</c>, <c>PhoneNumber</c>,
/// <c>IpAddress</c>, <c>Password</c>) has its value replaced, and an <b>e-mail address inside any text</b> is replaced
/// whatever the property is called. Used by the logging pipeline (<c>AddTrislabLogging</c>) and by the BFF's
/// front-end error endpoint.
/// </summary>
public static partial class PersonalDataRedactor
{
    /// <summary>What replaces the value of a property named like personal data.</summary>
    public const string Redacted = "[redacted]";

    /// <summary>What replaces an e-mail address found inside a text.</summary>
    public const string RedactedEmail = "[email]";

    [GeneratedRegex(@"[A-Za-z0-9._%+\-']+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex EmailPattern();

    // The name of a property that holds personal data or a secret, whatever its case, with or without separators.
    [GeneratedRegex(
        @"^(.*(email|phone|mobile|secret|password|apikey|token)(address|number)?|firstname|lastname|surname|fullname|displayname|username|(ip|remoteip|clientip|sourceip)(address)?|iban|authorization|connectionstring)$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 250)]
    private static partial Regex PersonalName();

    /// <summary>Whether a property or tag called <paramref name="name"/> holds personal data or a secret.</summary>
    public static bool IsPersonalName(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        // "user_email", "User.Email", "user-email" and "userEmail" are one name.
        var squashed = name.Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace(".", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal);
        return PersonalName().IsMatch(squashed) || PersonalName().IsMatch(name);
    }

    /// <summary>Whether <paramref name="text"/> holds an e-mail address.</summary>
    public static bool ContainsEmail(string? text) =>
        !string.IsNullOrEmpty(text) && text.Contains('@', StringComparison.Ordinal) && EmailPattern().IsMatch(text);

    /// <summary>The text with every e-mail address replaced by <see cref="RedactedEmail"/>.</summary>
    public static string? RedactText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        if (text.Contains('@', StringComparison.Ordinal))
        {
            // The user and password of an address (https://user:pw@host) first, so the host stays readable.
            if (text.Contains("://", StringComparison.Ordinal))
            {
                text = UserInfoPattern().Replace(text, Redacted + "@");
            }

            text = EmailPattern().Replace(text, RedactedEmail);
        }

        // A bearer token, a JWT and a secret in a query string are as private as an address.
        if (text.Contains("eyJ", StringComparison.Ordinal) || text.Contains("earer ", StringComparison.Ordinal)
            || text.Contains('=', StringComparison.Ordinal))
        {
            text = SecretPattern().Replace(text, m => m.Groups["key"].Success ? m.Groups["key"].Value + "=" + Redacted : Redacted);
        }

        return text;
    }

    /// <summary>A query string (with or without its <c>?</c>) with every value replaced and the names kept: <c>a=[redacted]&amp;b=[redacted]</c>.</summary>
    public static string RedactQueryString(string? query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return string.Empty;
        }

        var hasMark = query[0] == '?';
        var pairs = (hasMark ? query[1..] : query).Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair =>
            {
                var eq = pair.IndexOf('=', StringComparison.Ordinal);
                var name = eq >= 0 ? pair[..eq] : pair;
                return RedactText(name) + "=" + Redacted;
            });
        return (hasMark ? "?" : string.Empty) + string.Join('&', pairs);
    }

    /// <summary>An address with its query string redacted by <see cref="RedactQueryString"/>, its fragment cut, and any e-mail in the rest replaced.</summary>
    public static string? RedactAddress(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return url;
        }

        var hash = url.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0)
        {
            url = url[..hash];
        }

        var mark = url.IndexOf('?', StringComparison.Ordinal);
        return mark < 0 ? RedactText(url) : RedactText(url[..mark]) + RedactQueryString(url[mark..]);
    }

    [GeneratedRegex(@"(?<=://)[^\s/@?#]+@", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex UserInfoPattern();

    [GeneratedRegex(
        @"(?<![A-Za-z0-9_-])eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]*|[Bb]earer\s+[A-Za-z0-9._~+/=-]+|(?<=[?&;\s])(?<key>token|access_token|refresh_token|id_token|code|key|apikey|secret|password)=[^&\s]+",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex SecretPattern();
}
