namespace Trislab.Framework.Shared.Constants;

/// <summary>
/// Cross-cutting platform permissions that don't belong to a specific business module.
/// Registered automatically during <c>AddTrislabPlatform</c>.
/// </summary>
public static class SystemPermissions
{
    public static class Hangfire
    {
        public const string Resource = nameof(Hangfire);
        public const string View = $"Permissions.{Resource}.View";
    }

    public static class Dashboard
    {
        public const string Resource = nameof(Dashboard);
        public const string View = $"Permissions.{Resource}.View";
    }

    /// <summary>
    /// The health report with every check's details (<c>GET /api/health/details</c>). Not Basic: the
    /// Admins of a tenant and the operator. The probes, <c>/api/health/live</c> and <c>/ready</c>,
    /// stay anonymous and answer the overall status only.
    /// </summary>
    public static class Health
    {
        public const string Resource = nameof(Health);
        public const string View = $"Permissions.{Resource}.View";
    }

    /// <summary>
    /// The OpenAPI documents and the Scalar reference page wherever they are on outside Development (ADR-015). Not Basic:
    /// the Admins of a tenant, who integrate with the API, and the product admin.
    /// </summary>
    public static class OpenApi
    {
        public const string Resource = nameof(OpenApi);
        public const string View = $"Permissions.{Resource}.View";
    }

    public static IReadOnlyList<TrislabPermission> All { get; } =
    [
        new("View Hangfire",  ActionConstants.View, Hangfire.Resource,  IsBasic: true),
        new("View Dashboard", ActionConstants.View, Dashboard.Resource, IsBasic: true),
        new("View Health",    ActionConstants.View, Health.Resource),
        new("View OpenApi",   ActionConstants.View, OpenApi.Resource),
    ];
}
