using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Trislab.Framework.Web.OpenApi;

public sealed class OpenApiOptions
{
    /// <summary>
    /// Whether the host serves its OpenAPI documents and the Scalar reference page: <c>OpenApiOptions:Enabled</c> when
    /// it is set, otherwise only in Development (ADR-015 of tl-product-ideas). Outside Development they need
    /// <see cref="Trislab.Framework.Shared.Constants.SystemPermissions.OpenApi.View"/>.
    /// </summary>
    public static bool IsEnabled(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        return configuration.GetValue<bool?>("OpenApiOptions:Enabled") ?? environment.IsDevelopment();
    }

    public required string Title { get; init; }
    public string Version { get; init; } = "v1";
    public required string Description { get; init; }

    /// <summary>
    /// API versions to generate OpenAPI documents for (e.g., ["v1", "v2"]).
    /// Defaults to ["v1"] if not specified.
    /// </summary>
    public string[]? Versions { get; init; }

    public ContactOptions? Contact { get; init; }
    public LicenseOptions? License { get; init; }

    public sealed class ContactOptions
    {
        public string? Name { get; init; }
        public Uri? Url { get; init; }
        public string? Email { get; init; }
    }

    public sealed class LicenseOptions
    {
        public string? Name { get; init; }
        public Uri? Url { get; init; }
    }
}