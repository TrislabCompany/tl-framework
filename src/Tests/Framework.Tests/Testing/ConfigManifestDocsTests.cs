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

        var problems = ConfigManifestChecks.DocsTableMatchesManifest(ConfigManifest.Parse(Manifest), path, "web", update: true);

        problems.Count.ShouldBe(2);
        problems.ShouldAllBe(p => p.Contains("is missing", StringComparison.Ordinal));
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_RewriteOnlyTheTableAndKeepLineEndings_When_Updating()
    {
        var manifest = ConfigManifest.Parse(Manifest);
        var path = Write(Doc("| old |", "\r\n"));

        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api", update: true).ShouldBeEmpty();

        var text = File.ReadAllText(path);
        text.ShouldBe(Doc(manifest.ToMarkdownTable().Replace("\n", "\r\n", StringComparison.Ordinal), "\r\n"));
        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api").ShouldBeEmpty();
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_Rewrite_When_TheVariableIsSet()
    {
        var manifest = ConfigManifest.Parse(Manifest);
        var path = Write(Doc("| old |"));
        Environment.SetEnvironmentVariable(ConfigManifestChecks.UpdateDocsVariable, "1");

        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api").ShouldBeEmpty();

        File.ReadAllText(path).ShouldBe(Doc(manifest.ToMarkdownTable()));
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_ReturnNothing_When_CrlfDocMatches()
    {
        var manifest = ConfigManifest.Parse(Manifest);
        var path = Write(Doc(manifest.ToMarkdownTable().Replace("\n", "\r\n", StringComparison.Ordinal), "\r\n"));

        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api").ShouldBeEmpty();
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_NotTouchTheFile_When_UpdatingAMatchingTable()
    {
        var manifest = ConfigManifest.Parse(Manifest);
        var path = Write(Doc(manifest.ToMarkdownTable()) + "trailing   ");
        var before = File.ReadAllBytes(path);
        var stamp = File.GetLastWriteTimeUtc(path);

        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api", update: true).ShouldBeEmpty();

        File.ReadAllBytes(path).ShouldBe(before);
        File.GetLastWriteTimeUtc(path).ShouldBe(stamp);
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_KeepTheByteOrderMark_When_Updating()
    {
        var manifest = ConfigManifest.Parse(Manifest);
        var path = Write("");
        File.WriteAllText(path, Doc("| old |"), new System.Text.UTF8Encoding(true));

        ConfigManifestChecks.DocsTableMatchesManifest(manifest, path, "api", update: true).ShouldBeEmpty();

        File.ReadAllBytes(path).Take(3).ShouldBe([0xEF, 0xBB, 0xBF]);
        File.ReadAllText(path).ShouldBe(Doc(manifest.ToMarkdownTable()));
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_ReportRepeatedMarkers()
    {
        var path = Write(Doc("| old |") + "<!-- config-manifest:start api -->\n");

        var problems = ConfigManifestChecks.DocsTableMatchesManifest(ConfigManifest.Parse(Manifest), path, "api", update: true);

        problems.ShouldHaveSingleItem().ShouldContain("appears 2 times");
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_ReportEndBeforeStart()
    {
        var path = Write("<!-- config-manifest:end api -->\n<!-- config-manifest:start api -->\n");

        var problems = ConfigManifestChecks.DocsTableMatchesManifest(ConfigManifest.Parse(Manifest), path, "api", update: true);

        problems.ShouldHaveSingleItem().ShouldContain("before its start marker");
    }

    [Fact]
    public void DocsTableMatchesManifest_Should_ReportAMissingFile()
    {
        var problems = ConfigManifestChecks.DocsTableMatchesManifest(ConfigManifest.Parse(Manifest), Path.Combine(_directory, "none.md"), "api");

        problems.ShouldHaveSingleItem().ShouldContain("does not exist");
    }

    [Fact]
    public void ToMarkdownTable_Should_ShowEmptyAndBacktickDefaults_AndRequiredFirst()
    {
        var lines = ConfigManifest.Parse("""
            { "settings": [
              { "key": "A", "type": "string", "default": "", "setBy": "product", "environments": ["local"] },
              { "key": "B", "type": "string", "default": "a`b", "setBy": "", "environments": ["local"] },
              { "key": "C", "type": "string", "default": "x", "required": true, "setBy": "stamp", "environments": ["local"] }
            ] }
            """).ToMarkdownTable().Split('\n');

        lines[2].ShouldContain("| `\"\"` |");
        lines[3].ShouldContain("| `` a`b `` | - |");
        lines[4].ShouldContain("| required |");
    }

    [Fact]
    public void SettingsHaveDescriptions_Should_NameSettingsWithoutOne()
    {
        var problems = ConfigManifestChecks.SettingsHaveDescriptions(ConfigManifest.Parse(Manifest));

        problems.Count.ShouldBe(1);
        problems[0].ShouldStartWith("Mail:Password:");
    }
}
