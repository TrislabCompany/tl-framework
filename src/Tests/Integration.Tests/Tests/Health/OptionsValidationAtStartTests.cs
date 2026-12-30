using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Framework.Testing;

namespace Integration.Tests.Tests.Health;

/// <summary>
/// ADR-016: every option of the framework is validated at start in every environment. Runs on the test host, which
/// registers every module, so a new options class that skips <c>ValidateOnStart()</c> fails here.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class OptionsValidationAtStartTests
{
    private readonly TrislabWebApplicationFactory _factory;

    public OptionsValidationAtStartTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void EveryFrameworkOptionsClass_Should_BeValidatedOnStart()
    {
        IServiceCollection? registered = null;
        using var host = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => registered = services));
        _ = host.Server;

        registered.ShouldNotBeNull();
        ConfigManifestChecks.OptionsNotValidatedOnStart(registered, ["Trislab."]).ShouldBeEmpty();
    }
}
