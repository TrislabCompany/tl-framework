using Trislab.Framework.Testing;

namespace Framework.Tests.Testing;

// One class, so its tests run one after the other: the rewrite test sets a process-wide variable.
public sealed class ConfigManifestDocsTests : IDisposable
{
    private const string Manifest = """
        { "settings": [
          { "key": "Mail:Host", "env": "MAIL_HOST", "type": "string", "required": true, "setBy": "stamp", "environments": ["sandbox", "production"], "description": "SMTP host." },
          { "key": "Mail:Port", "type": "int", "default": "25", "setBy": "product", "environments": ["local", "sandbox"], "description": "Port a | b." },
          { "key": "Mail:Password", "type": "string", "secret": true, "setBy": "stamp", "environments": ["sandbox"] }
        ] }
        """;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "config-docs-" + Guid.NewGuid().ToString("N"));

    public ConfigManifestDocsTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(ConfigManifestChecks.UpdateDocsVariable, null);
        Directory.Delete(_directory, recursive: true);
    }

    private string Write(string text)
    {
        var path = Path.Combine(_directory, "configuration.md");
        File.WriteAllText(path, text);
        return path;
    }

    private static string Doc(string table, string newline = "\n")
        => string.Join(newline, "# Configuration", "Hand-written.", "<!-- config-manifest:start api -->", table, "<!-- config-manifest:end api -->", "Platform variables.", "");

    [Fact]
    public void ToMarkdownTable_Should_RenderRowsInOrderAndEscapePipes()
    {
        var lines = ConfigManifest.Parse(Manifest).ToMarkdownTable().Split('\n');

        lines.Length.ShouldBe(5);
        lines[0].ShouldStartWith("| Key | Variable | Type | Default |");
        lines[2].ShouldBe("| `Mail:Host` | `MAIL_HOST` | string | required | stamp | sandbox, production | SMTP host. |");
        lines[3].ShouldBe("| `Mail:Port` | - | int | `25` | product | local, sandbox | Port a \\| b. |");
        lines[4].ShouldContain("string (secret)");
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_ReturnNothing_When_TableMatches()
    {
        var manifest = ConfigManifest.Parse(Manifest);
        var path = Write(Doc(manifest.ToMarkdownTable()));

        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api").ShouldBeEmpty();
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_TellHowToFix_When_TableDiffers()
    {
        var path = Write(Doc("| old |"));

        var problems = ConfigManifestChecks.DocsTableMatchesManifest(ConfigManifest.Parse(Manifest), path, "api");

        problems.Count.ShouldBe(1);
        problems[0].ShouldContain("UPDATE_CONFIG_DOCS=1");
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_ReportMissingMarkers_Even_WhenUpdating()
    {
        var path = Write(Doc("| old |"));
        Environment.SetEnvironmentVariable(ConfigManifestChecks.UpdateDocsVariable, "1");

        var problems = ConfigManifestChecks.DocsTableMatchesManifest(ConfigManifest.Parse(Manifest), path, "web");

        problems.Count.ShouldBe(1);
        problems[0].ShouldContain("markers");
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_RewriteOnlyTheTableAndKeepLineEndings_When_Updating()
    {
        var manifest = ConfigManifest.Parse(Manifest);
        var path = Write(Doc("| old |", "\r\n"));
        Environment.SetEnvironmentVariable(ConfigManifestChecks.UpdateDocsVariable, "1");

        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api").ShouldBeEmpty();

        var text = File.ReadAllText(path);
        text.ShouldBe(Doc(manifest.ToMarkdownTable().Replace("\n", "\r\n", StringComparison.Ordinal), "\r\n"));
        Environment.SetEnvironmentVariable(ConfigManifestChecks.UpdateDocsVariable, null);
        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api").ShouldBeEmpty();
    }

    [Fact]
    public void SettingsHaveDescriptions_Should_NameSettingsWithoutOne()
    {
        var problems = ConfigManifestChecks.SettingsHaveDescriptions(ConfigManifest.Parse(Manifest));

        problems.Count.ShouldBe(1);
        problems[0].ShouldStartWith("Mail:Password:");
    }
}
