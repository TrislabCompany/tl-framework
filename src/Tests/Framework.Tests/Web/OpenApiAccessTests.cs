using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Trislab.Framework.Shared.Constants;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Framework.Web.OpenApi;
using Xunit;

namespace Framework.Tests.Web;

/// <summary>
/// The OpenAPI documents and the Scalar page (ADR-015 of tl-product-ideas): on by default only in Development, where they
/// are public for the developer's browser; anywhere they are turned on otherwise, they need
/// <see cref="SystemPermissions.OpenApi.View"/>.
/// </summary>
public sealed class OpenApiAccessTests
{
    [Theory]
    [InlineData("Development", null, true)]
    [InlineData("Production", null, false)]
    [InlineData("Staging", null, false)]
    [InlineData("Production", "true", true)]
    [InlineData("Development", "false", false)]
    public void IsEnabled_Should_DefaultToDevelopmentOnly(string environment, string? setting, bool expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(setting is null ? [] : [new("OpenApiOptions:Enabled", setting)])
            .Build();

        OpenApiOptions.IsEnabled(configuration, new Env(environment)).ShouldBe(expected);
    }

    [Fact]
    public void Endpoints_Should_BePublic_InDevelopment()
    {
        var endpoints = MapOpenApi("Development");

        endpoints.ShouldNotBeEmpty();
        endpoints.ShouldAllBe(e => e.Metadata.GetMetadata<IAllowAnonymous>() != null);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Endpoints_Should_NeedThePermission_OutsideDevelopment(string environment)
    {
        var endpoints = MapOpenApi(environment);

        endpoints.ShouldNotBeEmpty();
        foreach (var endpoint in endpoints)
        {
            endpoint.Metadata.GetMetadata<IAllowAnonymous>().ShouldBeNull(endpoint.DisplayName);
            endpoint.Metadata.GetOrderedMetadata<RequiredPermissionAttribute>()
                .ShouldContain(p => p.RequiredPermissions.Contains(SystemPermissions.OpenApi.View), endpoint.DisplayName);
        }
    }

    [Fact]
    public void Permission_Should_BeRegisteredAndNotBasic()
    {
        var permission = SystemPermissions.All.Single(p => p.Name == SystemPermissions.OpenApi.View);

        permission.IsBasic.ShouldBeFalse();
        permission.IsRoot.ShouldBeFalse();
    }

    private static List<RouteEndpoint> MapOpenApi(string environment)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(
        [
            new("OpenApiOptions:Title", "Test"),
            new("OpenApiOptions:Description", "Test"),
        ]);
        builder.Services.AddTrislabOpenApi(builder.Configuration);
        var app = builder.Build();

        app.UseTrislabOpenApi();

        return ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .ToList();
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
