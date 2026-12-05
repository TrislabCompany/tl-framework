using System.Text;
using System.Text.RegularExpressions;

namespace Trislab.Framework.Testing;

public static partial class ConfigManifestChecks
{
    /// <summary>The environment variable that makes <see cref="DocsTableMatchesManifest"/> rewrite the table instead of failing.</summary>
    public const string UpdateDocsVariable = "UPDATE_CONFIG_DOCS";

    /// <summary>
    /// Checks that the table of <paramref name="docsPath"/> between <c>&lt;!-- config-manifest:start NAME --&gt;</c> and
    /// <c>&lt;!-- config-manifest:end NAME --&gt;</c> is the table <see cref="ConfigManifest.ToMarkdownTable"/> renders.
    /// When the environment variable <see cref="UpdateDocsVariable"/> is set (to anything but empty or <c>0</c>), the table is
    /// written into the file instead and no problem is returned; the line endings of the file are kept. Text outside the
    /// markers is never touched. Missing markers are always a problem: add them where the table belongs.
    /// </summary>
    /// <param name="manifest">The app's manifest.</param>
    /// <param name="docsPath">The Markdown file, for example <c>docs/configuration.md</c>.</param>
    /// <param name="name">The name in the markers; one file can hold the tables of several apps.</param>
    public static IReadOnlyList<string> DocsTableMatchesManifest(ConfigManifest manifest, string docsPath, string name)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(docsPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var start = $"<!-- config-manifest:start {name} -->";
        var end = $"<!-- config-manifest:end {name} -->";
        var text = File.ReadAllText(docsPath);
        var from = text.IndexOf(start, StringComparison.Ordinal);
        var to = from < 0 ? -1 : text.IndexOf(end, from + start.Length, StringComparison.Ordinal);
        if (from < 0 || to < 0)
        {
            return [$"{docsPath}: the markers {start} and {end} are missing; add them around the settings table of {name}, then run the test with {UpdateDocsVariable}=1."];
        }

        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var rendered = manifest.ToMarkdownTable().Replace("\n", newline, StringComparison.Ordinal);
        var current = text[(from + start.Length)..to];
        if (Normalize(current) == Normalize(rendered))
        {
            return [];
        }

        var update = Environment.GetEnvironmentVariable(UpdateDocsVariable);
        if (!string.IsNullOrEmpty(update) && update != "0")
        {
            var block = newline + rendered + newline;
            File.WriteAllText(docsPath, string.Concat(text.AsSpan(0, from + start.Length), block, text.AsSpan(to)));
            return [];
        }

        return [$"{docsPath}: the table {name} does not match config-manifest.json; run the test with {UpdateDocsVariable}=1 to rewrite it, and edit the manifest, never the table."];
    }

    /// <summary>Finds the settings with no description: the generated docs need one line for each.</summary>
    /// <param name="manifest">The app's manifest.</param>
    public static IReadOnlyList<string> SettingsHaveDescriptions(ConfigManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return manifest.Settings
            .Where(s => !string.IsNullOrWhiteSpace(s.Key) && string.IsNullOrWhiteSpace(s.Description))
            .Select(s => $"{s.Key}: description is empty; write one line in config-manifest.json.")
            .ToList();
    }

    private static string Normalize(string text)
        => string.Join("\n", LineBreak().Split(text.Trim()).Select(l => l.TrimEnd()));

    [GeneratedRegex(@"\r\n|\n")]
    private static partial Regex LineBreak();
}
