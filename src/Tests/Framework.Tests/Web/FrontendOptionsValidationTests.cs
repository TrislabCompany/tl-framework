using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Trislab.Framework.Web;
using Trislab.Framework.Web.Frontend;

namespace Framework.Tests.Web;

public sealed class FrontendOptionsValidationTests
{
    // Not builder.Build(): the container is not complete without the modules, and nothing needs it. The
    // host runs IAsyncStartupValidator before it starts; running only that is the same check.
    private static ServiceProvider Build(Dictionary<string, string?> values, bool enableFrontendOrigins)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            // The platform's own required options; the test is about FrontendOptions.
            ["DatabaseOptions:ConnectionString"] = "Host=localhost;Database=test",
        });
        builder.Configuration.AddInMemoryCollection(values);
        builder.AddTrislabPlatform(o =>
        {
            o.EnableCors = false;
            o.EnableOpenApi = false;
            o.EnableOpenTelemetry = false;
            o.EnableIdempotency = false;
            o.EnableFrontendOrigins = enableFrontendOrigins;
        });
        return builder.Services.BuildServiceProvider();
    }

    private static Task ValidateAtStart(IServiceProvider provider)
        => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("app.example.com")]
    [InlineData("ftp://app.example.com")]
    public async Task Start_Should_Fail_NamingTheKey_When_DefaultOriginIsMissingOrNotAnHttpUrl(string? origin)
    {
        var values = new Dictionary<string, string?> { ["FrontendOptions:DefaultOrigin"] = origin };
        await using var app = Build(values, enableFrontendOrigins: true);

        var ex = await Should.ThrowAsync<Exception>(() => ValidateAtStart(app));

        ex.ToString().ShouldContain("FrontendOptions:DefaultOrigin");
    }

    [Fact]
    public async Task Start_Should_Fail_NamingTheEntry_When_AnAllowedOriginIsNotAnHttpUrl()
    {
        var values = new Dictionary<string, string?>
        {
            ["FrontendOptions:DefaultOrigin"] = "https://app.example.com",
            ["FrontendOptions:AllowedOrigins:0"] = "app.example.com",
        };
        await using var app = Build(values, enableFrontendOrigins: true);

        var ex = await Should.ThrowAsync<Exception>(() => ValidateAtStart(app));

        ex.ToString().ShouldContain("FrontendOptions:AllowedOrigins:0");
    }

    [Fact]
    public async Task Start_Should_Succeed_When_DefaultOriginIsAnHttpUrl()
    {
        var values = new Dictionary<string, string?> { ["FrontendOptions:DefaultOrigin"] = "https://app.example.com" };
        await using var app = Build(values, enableFrontendOrigins: true);

        await Should.NotThrowAsync(() => ValidateAtStart(app));
    }

    [Fact]
    public async Task Start_Should_NeedNoValue_When_TheHostDoesNotUseFrontendOrigins()
    {
        await using var app = Build([], enableFrontendOrigins: false);

        await Should.NotThrowAsync(() => ValidateAtStart(app));
        app.GetService<IConfigureOptions<FrontendOptions>>().ShouldBeNull();
        app.GetService<IFrontendOriginResolver>().ShouldBeNull();
    }
}
