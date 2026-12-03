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
    private static ServiceProvider Build(Dictionary<string, string?> values, bool enableFrontendOrigins, string environment = "Production")
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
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

    [Theory]
    [InlineData("https://app.example.com/path")]
    [InlineData("https://app.example.com?x=1")]
    [InlineData("https://app.example.com/?x=1")]
    [InlineData("https://app.example.com#top")]
    [InlineData("https://user@app.example.com")]
    [InlineData("https://user:secret@app.example.com")]
    public async Task Start_Should_Fail_When_DefaultOriginIsNotAnOriginOnly(string origin)
    {
        var values = new Dictionary<string, string?> { ["FrontendOptions:DefaultOrigin"] = origin };
        await using var app = Build(values, enableFrontendOrigins: true);

        var ex = await Should.ThrowAsync<Exception>(() => ValidateAtStart(app));

        ex.ToString().ShouldContain("FrontendOptions:DefaultOrigin must be an origin only");
    }

    [Theory]
    [InlineData("https://app.example.com/path")]
    [InlineData("https://app.example.com?x=1")]
    [InlineData("https://app.example.com#top")]
    [InlineData("https://user@app.example.com")]
    public async Task Start_Should_Fail_When_AnAllowedOriginIsNotAnOriginOnly(string origin)
    {
        var values = new Dictionary<string, string?>
        {
            ["FrontendOptions:DefaultOrigin"] = "https://app.example.com",
            ["FrontendOptions:AllowedOrigins:0"] = origin,
        };
        await using var app = Build(values, enableFrontendOrigins: true);

        var ex = await Should.ThrowAsync<Exception>(() => ValidateAtStart(app));

        ex.ToString().ShouldContain("FrontendOptions:AllowedOrigins:0 must be an origin only");
    }

    [Theory]
    [InlineData("https://app.example.com")]
    [InlineData("https://app.example.com/")]
    [InlineData("https://app.example.com:8443")]
    [InlineData("http://localhost:5174")]
    [InlineData("http://127.0.0.1:5174")]
    [InlineData("http://[::1]:5174")]
    public async Task Start_Should_Succeed_When_OriginsAreHttpsOrLoopbackOutsideDevelopment(string origin)
    {
        var values = new Dictionary<string, string?>
        {
            ["FrontendOptions:DefaultOrigin"] = origin,
            ["FrontendOptions:AllowedOrigins:0"] = origin,
        };
        await using var app = Build(values, enableFrontendOrigins: true);

        await Should.NotThrowAsync(() => ValidateAtStart(app));
    }

    [Theory]
    [InlineData("http://app.example.com", "DefaultOrigin")]
    [InlineData("http://192.168.1.10:5174", "DefaultOrigin")]
    [InlineData("http://localhost.example.com", "DefaultOrigin")]
    public async Task Start_Should_Fail_When_DefaultOriginIsHttpOutsideDevelopmentAndNotLoopback(string origin, string key)
    {
        var values = new Dictionary<string, string?> { [$"FrontendOptions:{key}"] = origin };
        await using var app = Build(values, enableFrontendOrigins: true);

        var ex = await Should.ThrowAsync<Exception>(() => ValidateAtStart(app));

        ex.ToString().ShouldContain("FrontendOptions:DefaultOrigin must use https outside Development");
    }

    [Fact]
    public async Task Start_Should_Fail_When_AnAllowedOriginIsHttpOutsideDevelopment()
    {
        var values = new Dictionary<string, string?>
        {
            ["FrontendOptions:DefaultOrigin"] = "https://app.example.com",
            ["FrontendOptions:AllowedOrigins:0"] = "http://admin.example.com",
        };
        await using var app = Build(values, enableFrontendOrigins: true);

        var ex = await Should.ThrowAsync<Exception>(() => ValidateAtStart(app));

        ex.ToString().ShouldContain("FrontendOptions:AllowedOrigins:0 must use https outside Development");
    }

    [Fact]
    public async Task Start_Should_AllowHttp_When_TheEnvironmentIsDevelopment()
    {
        var values = new Dictionary<string, string?> { ["FrontendOptions:DefaultOrigin"] = "http://app.example.com" };
        await using var app = Build(values, enableFrontendOrigins: true, environment: "Development");

        await Should.NotThrowAsync(() => ValidateAtStart(app));
    }

    [Fact]
    public async Task Start_Should_NeedNoValue_When_TheHostDoesNotUseFrontendOrigins()
    {
        await using var app = Build([], enableFrontendOrigins: false);

        await Should.NotThrowAsync(() => ValidateAtStart(app));
        app.GetService<IConfigureOptions<FrontendOptions>>().ShouldBeNull();
        using var scope = app.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IFrontendOriginResolver>();
        Should.Throw<InvalidOperationException>(() => resolver.ResolveDefault()).Message.ShouldContain("EnableFrontendOrigins");
    }
}
