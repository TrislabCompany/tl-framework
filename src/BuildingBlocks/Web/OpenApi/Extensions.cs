using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Identity.Authorization;

namespace Trislab.Framework.Web.OpenApi;

public static class Extensions
{
    /// <summary>
    /// Registers OpenAPI documents per API version. Each version gets a separate document
    /// (e.g., /openapi/v1.json) with endpoints filtered to that version group.
    /// To add a new version, add another entry to the <c>OpenApiOptions:Versions</c> array
    /// or call <c>AddOpenApi("v2", ...)</c> after this method.
    /// </summary>
    public static IServiceCollection AddTrislabOpenApi(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<OpenApiOptions>()
            .Bind(configuration.GetSection(nameof(OpenApiOptions)))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Title), "OpenApi:Title is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Description), "OpenApi:Description is required.")
            .ValidateOnStart();

        var tlOptions = configuration.GetSection(nameof(OpenApiOptions)).Get<OpenApiOptions>();

        // One OpenAPI document per API version. Asp.Versioning's GroupNameFormat "'v'VVV" groups
        // endpoints as "v1", "v2", …; each AddOpenApi(groupName) includes only that group's endpoints.
        var versions = tlOptions?.Versions is { Length: > 0 } ? tlOptions.Versions : ["v1"];
        foreach (var version in versions)
        {
            services.AddOpenApi(version, options =>
            {
                options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
                options.AddDocumentTransformer((document, context, _) =>
                {
                    var provider = context.ApplicationServices;
                    var openApi = provider.GetRequiredService<IOptions<OpenApiOptions>>().Value;

                    document.Info = new OpenApiInfo
                    {
                        Title = openApi.Title,
                        Version = version,
                        Description = openApi.Description,
                        Contact = openApi.Contact is null ? null : new OpenApiContact
                        {
                            Name = openApi.Contact.Name,
                            Url = openApi.Contact.Url,
                            Email = openApi.Contact.Email
                        },
                        License = openApi.License is null ? null : new OpenApiLicense
                        {
                            Name = openApi.License.Name,
                            Url = openApi.License.Url
                        }
                    };
                    return Task.CompletedTask;
                });
            });
        }

        return services;
    }

    /// <summary>
    /// Maps the OpenAPI documents and the Scalar reference page. In Development they are public, for the developer's
    /// browser; anywhere else they need <see cref="SystemPermissions.OpenApi.View"/>, like any other endpoint.
    /// </summary>
    public static void UseTrislabOpenApi(
        this WebApplication app,
        string openApiPath = "/openapi/{documentName}.json")
    {
        ArgumentNullException.ThrowIfNull(app);

        var document = app.MapOpenApi(openApiPath);

        var reference = app.MapScalarApiReference(options =>
        {
            var configuration = app.Configuration;
            options
                .WithTitle(configuration["OpenApi:Title"] ?? "Trislab API")
                .WithTheme(Scalar.AspNetCore.ScalarTheme.Alternate)
                .EnableDarkMode()
                .HideModels()
                .WithOpenApiRoutePattern(openApiPath)
                .AddPreferredSecuritySchemes("Bearer");
        });

        if (app.Environment.IsDevelopment())
        {
            document.AllowAnonymous();
            reference.AllowAnonymous();
        }
        else
        {
            RequireViewPermission(document);
            RequireViewPermission(reference);
        }
    }

    // Scalar marks its own endpoint AllowAnonymous(), which would win over any permission: strip it last, after every
    // other convention, so the page and the document need the permission like every other endpoint.
    private static void RequireViewPermission(IEndpointConventionBuilder builder)
    {
        builder.RequirePermission(SystemPermissions.OpenApi.View);
        builder.Finally(endpoint =>
        {
            foreach (var anonymous in endpoint.Metadata.OfType<Microsoft.AspNetCore.Authorization.IAllowAnonymous>().ToList())
            {
                endpoint.Metadata.Remove(anonymous);
            }
        });
    }
}