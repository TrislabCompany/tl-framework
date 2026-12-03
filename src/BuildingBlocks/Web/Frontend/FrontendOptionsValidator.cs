using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Trislab.Framework.Web.Frontend;

/// <summary>
/// Validates <see cref="FrontendOptions"/> at start in every environment. <c>DefaultOrigin</c> is required, and it and every
/// <c>AllowedOrigins</c> entry must be an origin: scheme, host and optional port, no path (other than <c>/</c>), query,
/// fragment or user info. Outside Development the scheme must be <c>https</c>; <c>http</c> is allowed there only for
/// <c>localhost</c>, <c>127.0.0.1</c> and <c>[::1]</c>.
/// </summary>
internal sealed class FrontendOptionsValidator(IHostEnvironment environment) : IValidateOptions<FrontendOptions>
{
    public ValidateOptionsResult Validate(string? name, FrontendOptions options)
    {
        var failures = new List<string>();

        Check(options.DefaultOrigin, "FrontendOptions:DefaultOrigin", failures);
        for (var i = 0; i < options.AllowedOrigins.Length; i++)
        {
            Check(options.AllowedOrigins[i], $"FrontendOptions:AllowedOrigins:{i}", failures);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private void Check(string? value, string key, List<string> failures)
    {
        const string Example = "for example \"https://app.example.com\"";

        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            failures.Add($"{key} must be set to an absolute http(s) origin, {Example}.");
            return;
        }

        if (uri.UserInfo.Length > 0 || uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0
            || value.Contains('?', StringComparison.Ordinal) || value.Contains('#', StringComparison.Ordinal))
        {
            failures.Add($"{key} must be an origin only (scheme, host and port: no user info, path, query or fragment), {Example}.");
            return;
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !environment.IsDevelopment() && !IsLoopback(uri))
        {
            failures.Add($"{key} must use https outside Development (http is allowed only for localhost, 127.0.0.1 and [::1]), {Example}.");
        }
    }

    private static bool IsLoopback(Uri uri)
        => uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);
}
