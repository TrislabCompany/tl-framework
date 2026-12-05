using System.Text;
using System.Text.RegularExpressions;

namespace Trislab.Framework.Testing;

public static partial class ConfigManifestChecks
{
    /// <summary>The environment variable that makes <see cref="DocsTableMatchesManifest"/> rewrite the table instead of failing.</summary>
    public const string UpdateDocsVariable = "UPDATE_CONFIG_DOCS";

    private static readonly Lock DocsLock = new();

    /// <summary>
    /// Checks that the table of <paramref name="docsPath"/> between <c>&lt;!-- config-manifest:start NAME --&gt;</c> and
    /// <c>&lt;!-- config-manifest:end NAME --&gt;</c> is the table <see cref="ConfigManifest.ToMarkdownTable"/> renders.
    /// When updating (see <paramref name="update"/>), a table that differs is written into the file instead and no problem
    /// is returned; a file that already matches is not touched. The line endings and the byte order mark of the file are
    /// kept, and text outside the markers is never changed. A missing file, or markers that are missing, repeated or
    /// in the wrong order, are always a problem. The read, compare and write run under one lock, so two tests that
    /// rewrite tables of one file do not lose each other's change.
    /// </summary>
    /// <param name="manifest">The app's manifest.</param>
    /// <param name="docsPath">The Markdown file, for example <c>docs/configuration.md</c>. Pass the full path built from the repository root, never a path relative to <c>bin/</c>.</param>
    /// <param name="name">The name in the markers; one file can hold the tables of several apps.</param>
    /// <param name="update">True to rewrite, false to only check. Null (the default): rewrite when the environment variable <see cref="UpdateDocsVariable"/> is set to anything but empty or <c>0</c>.</param>
    public static IReadOnlyList<string> DocsTableMatchesManifest(ConfigManifest manifest, string docsPath, string name, bool? update = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(docsPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var path = Path.GetFullPath(docsPath);
        var start = $"<!-- config-manifest:start {name} -->";
        var end = $"<!-- config-manifest:end {name} -->";
        var updating = update ?? (Environment.GetEnvironmentVariable(UpdateDocsVariable) is { Length: > 0 } value && value != "0");

        lock (DocsLock)
        {
            if (!File.Exists(path))
            {
                return [$"{path}: the file does not exist; pass the path of docs/configuration.md built from the repository root (an absolute path), not one relative to bin/."];
            }

            var bytes = File.ReadAllBytes(path);
            var bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
            var text = new UTF8Encoding(false).GetString(bytes, bom ? Encoding.UTF8.Preamble.Length : 0, bytes.Length - (bom ? Encoding.UTF8.Preamble.Length : 0));

            var starts = Count(text, start);
            var ends = Count(text, end);
            if (starts != 1 || ends != 1)
            {
                var problems = new List<string>();
                if (starts != 1)
                {
                    problems.Add(starts == 0 ? $"{path}: the marker {start} is missing; add it above the settings table of {name}." : $"{path}: the marker {start} appears {starts} times; keep one.");
                }

                if (ends != 1)
                {
                    problems.Add(ends == 0 ? $"{path}: the marker {end} is missing; add it below the settings table of {name}." : $"{path}: the marker {end} appears {ends} times; keep one.");
                }

                return problems;
            }

            var from = text.IndexOf(start, StringComparison.Ordinal);
            var to = text.IndexOf(end, StringComparison.Ordinal);
            if (to < from)
            {
                return [$"{path}: the end marker of {name} is before its start marker; put {start} first, then the table, then {end}."];
            }

            var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var rendered = manifest.ToMarkdownTable().Replace("\n", newline, StringComparison.Ordinal);
            var current = text[(from + start.Length)..to];
            if (Normalize(current) == Normalize(rendered))
            {
                return [];
            }

            if (!updating)
            {
                return [$"{path}: the table {name} does not match config-manifest.json; run the test with {UpdateDocsVariable}=1 to rewrite it, and edit the manifest, never the table."];
            }

            var result = string.Concat(text.AsSpan(0, from + start.Length), (newline + rendered + newline).AsSpan(), text.AsSpan(to));
            File.WriteAllBytes(path, [.. bom ? Encoding.UTF8.Preamble.ToArray() : [], .. new UTF8Encoding(false).GetBytes(result)]);
            return [];
        }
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

    private static int Count(string text, string marker)
    {
        var count = 0;
        for (var i = text.IndexOf(marker, StringComparison.Ordinal); i >= 0; i = text.IndexOf(marker, i + marker.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string Normalize(string text)
        => string.Join("\n", LineBreak().Split(text.Trim()).Select(l => l.TrimEnd()));

    [GeneratedRegex(@"\r\n|\n")]
    private static partial Regex LineBreak();
}
