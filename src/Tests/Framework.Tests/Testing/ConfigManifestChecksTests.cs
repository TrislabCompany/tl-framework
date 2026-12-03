using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Framework.Testing;

namespace Framework.Tests.Testing;

public sealed class ConfigManifestChecksTests : IDisposable
{
    private const string FullManifest = """
        {
          // comments are allowed
          "settings": [
            { "key": "MailFixtureOptions:Host", "type": "string", "required": true, "setBy": "stamp", "environments": ["sandbox", "production"] },
            { "key": "MailFixtureOptions:Port", "type": "int", "default": "25", "setBy": "product", "environments": ["local", "sandbox", "production"] },
            { "key": "MailFixtureOptions:Password", "type": "string", "secret": true, "setBy": "stamp", "environments": ["sandbox", "production"] },
            { "key": "MailFixtureOptions:Retry:Count", "type": "int", "default": "3", "setBy": "product", "environments": ["local", "sandbox", "production"] },
            { "key": "Logging:LogLevel:Default", "type": "string", "default": "Information", "setBy": "product", "environments": ["local"], "external": true }
          ]
        }
        """;

    private static readonly string[] Prefixes = ["Framework.Tests"];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "config-manifest-" + Guid.NewGuid().ToString("N"));

    public ConfigManifestChecksTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static ServiceCollection Registered(bool validateOnStart)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        var builder = services.AddOptions<MailFixtureOptions>().BindConfiguration(nameof(MailFixtureOptions));
        if (validateOnStart)
        {
            builder.ValidateDataAnnotations().ValidateOnStart();
        }

        return services;
    }

    [Fact]
    public void OptionsMatchManifest_Should_ReturnNothing_When_EveryPropertyIsListed()
    {
        var manifest = ConfigManifest.Parse(FullManifest);

        var problems = ConfigManifestChecks.OptionsMatchManifest(manifest, Registered(true), assemblyPrefixes: Prefixes);

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void OptionsMatchManifest_Should_NamePropertyAndStaleEntry_When_TheyDiffer()
    {
        var manifest = ConfigManifest.Parse("""
            { "settings": [
              { "key": "MailFixtureOptions:Host", "type": "string", "required": true, "setBy": "stamp", "environments": ["sandbox"] },
              { "key": "MailFixtureOptions:Old", "type": "string", "setBy": "product", "environments": ["local"] }
            ] }
            """);

        var problems = ConfigManifestChecks.OptionsMatchManifest(manifest, Registered(true), assemblyPrefixes: Prefixes);

        problems.ShouldContain(p => p.StartsWith("MailFixtureOptions:Port:", StringComparison.Ordinal));
        problems.ShouldContain(p => p.StartsWith("MailFixtureOptions:Retry:Count:", StringComparison.Ordinal));
        problems.ShouldContain(p => p.StartsWith("MailFixtureOptions:Old:", StringComparison.Ordinal));
        problems.ShouldNotContain(p => p.StartsWith("MailFixtureOptions:Host:", StringComparison.Ordinal));
    }

    [Fact]
    public void OptionsMatchManifest_Should_UseTheMappedSection_When_ItDiffersFromTheTypeName()
    {
        var manifest = ConfigManifest.Parse(FullManifest.Replace("MailFixtureOptions:", "Mail:", StringComparison.Ordinal));
        var sections = new Dictionary<Type, string> { [typeof(MailFixtureOptions)] = "Mail" };

        var problems = ConfigManifestChecks.OptionsMatchManifest(manifest, Registered(true), sections, Prefixes);

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void OptionsNotValidatedOnStart_Should_NameTheType_When_ValidateOnStartIsMissing()
    {
        var problems = ConfigManifestChecks.OptionsNotValidatedOnStart(Registered(false), Prefixes);

        problems.Count.ShouldBe(1);
        problems[0].ShouldContain(nameof(MailFixtureOptions));
    }

    [Fact]
    public void OptionsNotValidatedOnStart_Should_ReturnNothing_When_ValidateOnStartIsSet()
    {
        ConfigManifestChecks.OptionsNotValidatedOnStart(Registered(true), Prefixes).ShouldBeEmpty();
    }

    [Fact]
    public void Validate_Should_RefuseADefaultOnARequiredOrSecretSetting()
    {
        var manifest = ConfigManifest.Parse("""
            { "settings": [
              { "key": "A:B", "type": "string", "default": "x", "required": true, "setBy": "stamp", "environments": ["sandbox"] },
              { "key": "A:C", "type": "string", "default": "x", "secret": true, "setBy": "stamp", "environments": ["sandbox"] },
              { "key": "A:D", "type": "string", "setBy": "nobody", "environments": [] }
            ] }
            """);

        var problems = manifest.Validate();

        problems.ShouldContain(p => p.StartsWith("A:B:", StringComparison.Ordinal) && p.Contains("required", StringComparison.Ordinal));
        problems.ShouldContain(p => p.StartsWith("A:C:", StringComparison.Ordinal) && p.Contains("secret", StringComparison.Ordinal));
        problems.ShouldContain(p => p.StartsWith("A:D:", StringComparison.Ordinal) && p.Contains("setBy", StringComparison.Ordinal));
        problems.ShouldContain(p => p.StartsWith("A:D:", StringComparison.Ordinal) && p.Contains("environments", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_Should_Throw_When_TheJsonHasAnUnknownMember()
    {
        Should.Throw<ConfigManifestException>(() => ConfigManifest.Parse("""{ "settings": [ { "key": "A:B", "typo": 1 } ] }"""));
    }

    [Fact]
    public void MissingRequiredSettings_Should_NameTheKey_When_ItHasNoValueInThatEnvironment()
    {
        var manifest = ConfigManifest.Parse(FullManifest);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MailFixtureOptions:Port"] = "587",
        }).Build();

        var problems = ConfigManifestChecks.MissingRequiredSettings(manifest, configuration, "sandbox");

        problems.ShouldBe(["MailFixtureOptions:Host: required in sandbox, but has no value."]);
        ConfigManifestChecks.MissingRequiredSettings(manifest, configuration, "local").ShouldBeEmpty();
    }

    [Fact]
    public void DevelopmentValuesStayInDevelopment_Should_AcceptDefaultsAndDevelopmentValues()
    {
        File.WriteAllText(Path.Combine(_directory, "appsettings.json"), """
            { "MailFixtureOptions": { "Host": "", "Port": 25, "Password": "", "Retry": { "Count": 3 } } }
            """);
        File.WriteAllText(Path.Combine(_directory, "appsettings.Development.json"), """
            { "MailFixtureOptions": { "Host": "localhost", "Password": "local-only" } }
            """);

        var problems = ConfigManifestChecks.DevelopmentValuesStayInDevelopment(ConfigManifest.Parse(FullManifest), _directory);

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void DevelopmentValuesStayInDevelopment_Should_RefuseLocalValuesAndEnvironmentFiles_Elsewhere()
    {
        File.WriteAllText(Path.Combine(_directory, "appsettings.json"), """
            { "MailFixtureOptions": { "Host": "localhost", "Port": 2525, "Password": "local-only", "Retry": { "Count": 3 } } }
            """);
        File.WriteAllText(Path.Combine(_directory, "appsettings.Production.json"), "{}");

        var problems = ConfigManifestChecks.DevelopmentValuesStayInDevelopment(ConfigManifest.Parse(FullManifest), _directory);

        problems.ShouldContain(p => p.StartsWith("appsettings.Production.json:", StringComparison.Ordinal));
        problems.ShouldContain(p => p.Contains("MailFixtureOptions:Host", StringComparison.Ordinal) && p.Contains("required", StringComparison.Ordinal));
        problems.ShouldContain(p => p.Contains("MailFixtureOptions:Password", StringComparison.Ordinal) && p.Contains("secret", StringComparison.Ordinal));
        problems.ShouldContain(p => p.Contains("MailFixtureOptions:Port", StringComparison.Ordinal) && p.Contains("default", StringComparison.Ordinal));
        problems.ShouldNotContain(p => p.Contains("Retry", StringComparison.Ordinal));
    }

    [Fact]
    public void Assert_Should_ThrowWithEveryProblem_When_ThereAreAny()
    {
        var ex = Should.Throw<ConfigManifestException>(() => ConfigManifestChecks.Assert(["one", "two"]));

        ex.Problems.ShouldBe(["one", "two"]);
        ex.Message.ShouldContain("two");
        Should.NotThrow(() => ConfigManifestChecks.Assert([]));
    }

    [Fact]
    public void OptionsNotValidatedOnStart_Should_Refuse_ValidateOnStartWithNothingToValidate()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddOptions<MailFixtureOptions>().BindConfiguration(nameof(MailFixtureOptions)).ValidateOnStart();

        var problems = ConfigManifestChecks.OptionsNotValidatedOnStart(services, Prefixes);

        problems.Count.ShouldBe(1);
        problems[0].ShouldContain("nothing validates it");
    }

    [Fact]
    public void OptionsMatchManifest_Should_CountPublicSettersAndGetOnlyCollections_AndSkipTheRest()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddOptions<ShapeFixtureOptions>().BindConfiguration(nameof(ShapeFixtureOptions)).ValidateDataAnnotations().ValidateOnStart();
        var manifest = ConfigManifest.Parse("""
            { "settings": [
              { "key": "ShapeFixtureOptions:Open", "type": "string", "setBy": "product", "environments": ["local"] },
              { "key": "ShapeFixtureOptions:Origins", "type": "string[]", "setBy": "product", "environments": ["local"] }
            ] }
            """);

        ConfigManifestChecks.OptionsMatchManifest(manifest, services, assemblyPrefixes: Prefixes).ShouldBeEmpty();
    }

    [Fact]
    public void Parse_Should_ReadNumberAndBooleanDefaultsAsText()
    {
        var manifest = ConfigManifest.Parse("""
            { "settings": [
              { "key": "A:N", "type": "int", "default": 45, "setBy": "product", "environments": ["local"] },
              { "key": "A:D", "type": "decimal", "default": 1.5, "setBy": "product", "environments": ["local"] },
              { "key": "A:B", "type": "bool", "default": true, "setBy": "product", "environments": ["local"] },
              { "key": "A:S", "type": "string", "default": "x", "setBy": "product", "environments": ["local"] }
            ] }
            """);

        manifest.Settings.Select(s => s.Default).ShouldBe(["45", "1.5", "true", "x"]);
    }

    [Fact]
    public void DevelopmentValuesStayInDevelopment_Should_CompareNumbersAndBooleansByValue()
    {
        File.WriteAllText(Path.Combine(_directory, "appsettings.json"), """
            { "A": { "N": 45.0, "B": true } }
            """);
        var manifest = ConfigManifest.Parse("""
            { "settings": [
              { "key": "A:N", "type": "int", "default": "45", "setBy": "product", "environments": ["local"] },
              { "key": "A:B", "type": "bool", "default": "True", "setBy": "product", "environments": ["local"] }
            ] }
            """);

        ConfigManifestChecks.DevelopmentValuesStayInDevelopment(manifest, _directory).ShouldBeEmpty();
    }

    [Fact]
    public void DevelopmentValuesStayInDevelopment_Should_ReportDuplicateKeys_InsteadOfThrowing()
    {
        File.WriteAllText(Path.Combine(_directory, "appsettings.json"), "{}");
        var manifest = ConfigManifest.Parse("""
            { "settings": [
              { "key": "A:N", "type": "int", "setBy": "product", "environments": ["local"] },
              { "key": "a:n", "type": "int", "setBy": "product", "environments": ["local"] }
            ] }
            """);

        var problems = ConfigManifestChecks.DevelopmentValuesStayInDevelopment(manifest, _directory);

        problems.ShouldContain(p => p.Contains("listed more than once", StringComparison.Ordinal));
    }

    [Fact]
    public void DevelopmentValuesStayInDevelopment_Should_OnlyCountEnvironmentNamesAsEnvironmentFiles()
    {
        File.WriteAllText(Path.Combine(_directory, "appsettings.json"), "{}");
        File.WriteAllText(Path.Combine(_directory, "appsettings.schema.json"), "{}");
        File.WriteAllText(Path.Combine(_directory, "appsettings.Production.local.json"), "{}");

        ConfigManifestChecks.DevelopmentValuesStayInDevelopment(ConfigManifest.Parse(FullManifest), _directory).ShouldBeEmpty();
    }

    public sealed class ShapeFixtureOptions
    {
        public string Open { get; init; } = "";

        public string Hidden { get; private set; } = "";

        public string ReadOnly => Hidden;

        public List<string> Origins { get; } = [];
    }

    public sealed class MailFixtureOptions
    {
        public string Host { get; init; } = "";

        public int Port { get; init; } = 25;

        public string Password { get; init; } = "";

        public RetryFixtureOptions Retry { get; init; } = new();
    }

    public sealed class RetryFixtureOptions
    {
        public int Count { get; init; } = 3;
    }
}
