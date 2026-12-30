using System.Text.RegularExpressions;
using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Framework.Bff;
using Trislab.Framework.Eventing;
using Trislab.Framework.Eventing.RabbitMq;
using Trislab.Framework.Storage;
using Trislab.Framework.Storage.S3;
using Trislab.Framework.Testing;
using Trislab.Framework.Web.BotProtection;
using Trislab.Framework.Web.Cors;

namespace Integration.Tests.Tests.Health;

/// <summary>
/// ADR-016: options that only some hosts register (a message broker, S3, the BFF, Turnstile) are validated at start too.
/// The test host does not enable them, so each registration path is built here. A guard scans the sources for every
/// <c>AddOptions&lt;XxxOptions&gt;</c> and fails on one that neither the test host nor a path below covers.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed partial class ConditionalOptionsValidationTests
{
    private static readonly string[] Prefixes = ["Trislab."];

    private readonly TrislabWebApplicationFactory _factory;

    public ConditionalOptionsValidationTests(TrislabWebApplicationFactory factory)
    {
        _factory = factory;
    }

    // One entry per branch: the registration as the host calls it, and the options class it must register.
    private static readonly string[] PathNames = ["RabbitMQ", "S3 storage", "BFF", "Turnstile", "CORS"];

    public static TheoryData<string> Paths() => new(PathNames);

    private static (ServiceCollection Services, Type Expected) Register(string path)
    {
        var values = new Dictionary<string, string?>
        {
            ["EventingOptions:Provider"] = "RabbitMQ",
            ["Storage:Provider"] = "s3",
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);

        switch (path)
        {
            case "RabbitMQ":
                services.AddEventingCore(configuration);
                return (services, typeof(RabbitMqOptions));
            case "S3 storage":
                services.AddTrislabStorage(configuration);
                return (services, typeof(S3StorageOptions));
            case "BFF":
                services.AddTrislabBff(configuration);
                return (services, typeof(BffOptions));
            case "Turnstile":
                services.AddTrislabTurnstile(configuration);
                return (services, typeof(TurnstileOptions));
            case "CORS":
                services.AddTrislabCors(configuration);
                return (services, typeof(CorsOptions));
            default:
                throw new ArgumentOutOfRangeException(nameof(path), path, null);
        }
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void ConditionalOptions_Should_BeValidatedOnStart_When_TheirPathIsRegistered(string path)
    {
        var (services, expected) = Register(path);

        ConfigManifestChecks.RegisteredOptionsTypes(services, Prefixes).ShouldContain(expected);
        ConfigManifestChecks.OptionsNotValidatedOnStart(services, Prefixes).ShouldBeEmpty();
    }

    [Fact]
    public void EveryOptionsClassTheSourcesRegister_Should_BeCoveredByTheTestHostOrAPathAbove()
    {
        IServiceCollection? registered = null;
        using var host = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => registered = services));
        _ = host.Server;

        var covered = ConfigManifestChecks.RegisteredOptionsTypes(registered!, Prefixes).Select(t => t.Name)
            .Concat(PathNames.Select(p => Register(p).Expected.Name))
            .ToHashSet();

        var root = SolutionRoot();
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var folder in new[] { "BuildingBlocks", "Modules" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", folder), "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
            {
                foreach (Match match in AddOptionsCall().Matches(File.ReadAllText(file)))
                {
                    found.Add(match.Groups[1].Value);
                }
            }
        }

        // Types of other libraries that a Trislab package configures with AddOptions.
        found.Remove("OpenIdConnectOptions");

        found.Where(name => !covered.Contains(name)).ShouldBeEmpty(
            "Registered with AddOptions<T> in the sources, but neither the test host nor a path in Paths() registers it: add the path.");
    }

    private static string SolutionRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "App.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("src/App.slnx not found above the test output.");
    }

    [GeneratedRegex(@"AddOptions<(\w+Options)>")]
    private static partial Regex AddOptionsCall();
}
