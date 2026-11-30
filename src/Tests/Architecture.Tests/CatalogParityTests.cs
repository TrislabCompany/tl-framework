using Trislab.Framework.Core.Localization;
using Shouldly;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace Architecture.Tests;

/// <summary>
/// Generic key-parity guard across EVERY JSON catalog, discovered by reflection.
///
/// Each module already has a hand-written parity test, but those only cover the modules
/// someone remembered to write one for — Notifications shipped a catalog with no parity
/// test at all. This closes that class of gap: a new module catalog is covered the moment
/// its assembly lands in the output, with no new test to write.
///
/// Every supported language is complete: the framework ships English and Slovenian, and a
/// product's first launches are Slovenian, so a key missing from a translated catalog fails
/// the build (Every_Neutral_Key_Has_A_Translation_In_Every_Supported_Language) rather than
/// showing English at run time. Also failing: a translated key the neutral catalog does not
/// declare (an orphan left by a rename or delete, which never resolves) and a translation
/// whose `{n}` placeholders differ from the neutral string.
/// </summary>
public sealed class CatalogParityTests
{
    /// <summary>
    /// A catalog marker is a `*Resources` type whose assembly embeds an en-US catalog file for it,
    /// `i18n/en-US/{Marker}.json` (TranslationCatalog). Anything else named `*Resources` is skipped.
    /// </summary>
    internal static List<Type> DiscoverCatalogMarkers()
    {
        var assemblies = ModuleAssemblyDiscovery.GetModuleAssemblies()
            .Append(typeof(SharedResources).Assembly)
            .Distinct()
            .ToList();

        var markers = new List<Type>();
        foreach (var assembly in assemblies)
        {
            foreach (var type in SafeGetTypes(assembly))
            {
                if (!type.IsClass || type.FullName is null) continue;
                if (!type.Name.EndsWith("Resources", StringComparison.Ordinal)) continue;
                if (TranslationCatalog.Exists(type))
                {
                    markers.Add(type);
                }
            }
        }

        return markers.OrderBy(t => t.FullName, StringComparer.Ordinal).ToList();
    }

    private static IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t is not null)!; }
    }

    /// <summary>
    /// Keys declared by this culture's OWN file, with no fallback, or null when there is no file.
    /// </summary>
    internal static Dictionary<string, string>? OwnEntries(Type marker, string culture) =>
        TranslationCatalog.Load(marker, culture)?.ToDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The `{0}`-style argument indexes a message consumes. Escaped braces (`{{`, `}}`) are
    /// stripped first so a literal brace is not mistaken for a placeholder.
    /// </summary>
    internal static SortedSet<int> PlaceholderIndexes(string value)
    {
        var unescaped = value.Replace("{{", string.Empty, StringComparison.Ordinal)
            .Replace("}}", string.Empty, StringComparison.Ordinal);

        var indexes = new SortedSet<int>();
        foreach (var match in PlaceholderPattern.Matches(unescaped).Cast<Match>())
        {
            indexes.Add(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
        }

        return indexes;
    }

    private static readonly Regex PlaceholderPattern =
        new(@"\{(\d+)(?::[^}]*)?\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [Fact]
    public void Every_Translated_Catalog_Stays_Consistent_With_Its_Neutral_Catalog()
    {
        var markers = DiscoverCatalogMarkers();

        // Never let a discovery regression read as a pass: if the reflection stops finding
        // catalogs, this test would otherwise assert nothing and go green.
        markers.Count.ShouldBeGreaterThanOrEqualTo(
            9,
            "expected the Core catalog plus one per module with translated text; discovery found fewer, so this " +
            "test would silently stop guarding the ones it lost");

        var violations = new List<string>();

        foreach (var marker in markers)
        {
            
            var neutral = OwnEntries(marker, SupportedCultures.Default);
            if (neutral is null || neutral.Count == 0)
            {
                violations.Add($"{marker.FullName}: neutral catalog is missing or empty");
                continue;
            }

            foreach (var tag in SupportedCultures.Tags)
            {
                // The en-US file is the neutral catalog every other language is checked against.
                if (tag == SupportedCultures.Default) continue;

                // A catalog nobody has translated yet is the same case as a missing key, one level up.
                var translated = OwnEntries(marker, tag);
                if (translated is null) continue;

                var extra = translated.Keys.Except(neutral.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();

                if (extra.Count > 0)
                {
                    violations.Add($"{marker.FullName} [{tag}]: {extra.Count} key(s) not in the neutral catalog — {string.Join(", ", extra)}");
                }

                // Matching keys are not enough. The caller passes ONE argument list for every
                // culture, so a translation consuming a different set of `{n}` placeholders than
                // the neutral string either drops data silently or throws FormatException at
                // render time — in the translated culture only, i.e. never on the reviewer's
                // machine. `{1}` present in Slovenian but not English is the dangerous
                // direction: string.Format throws when the index is out of range.
                foreach (var key in neutral.Keys.Intersect(translated.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal))
                {
                    var neutralArgs = PlaceholderIndexes(neutral[key]);
                    var translatedArgs = PlaceholderIndexes(translated[key]);

                    if (!neutralArgs.SetEquals(translatedArgs))
                    {
                        violations.Add(
                            $"{marker.FullName} [{tag}] key '{key}': placeholder mismatch — neutral uses " +
                            $"{{{string.Join(",", neutralArgs)}}} but {tag} uses {{{string.Join(",", translatedArgs)}}}");
                    }
                }
            }
        }

        violations.ShouldBeEmpty(
            "A translated catalog must not declare a key the neutral catalog lacks, " +
            "nor change a message's placeholders. " +
            "Violations:\n  " + string.Join("\n  ", violations));
    }

    [Fact]
    public void Every_Neutral_Key_Has_A_Translation_In_Every_Supported_Language()
    {
        var violations = new List<string>();

        foreach (var marker in DiscoverCatalogMarkers())
        {
                        var neutral = OwnEntries(marker, SupportedCultures.Default);
            if (neutral is null) continue;

            foreach (var tag in SupportedCultures.Tags)
            {
                if (tag == SupportedCultures.Default) continue;

                var translated = OwnEntries(marker, tag);
                var missing = neutral.Keys
                    .Where(key => translated is null || !translated.ContainsKey(key))
                    .OrderBy(key => key, StringComparer.Ordinal)
                    .ToList();

                if (missing.Count > 0)
                {
                    violations.Add($"{marker.FullName} [{tag}]: {missing.Count} key(s) not translated: {string.Join(", ", missing)}");
                }
            }
        }

        violations.ShouldBeEmpty(
            "Every text ships in every supported language. Add the missing keys to the " +
            "Localization/<tag>/<Marker>.json beside the en-US one. Violations:\n  " + string.Join("\n  ", violations));
    }
    /// <summary>
    /// The most keys one catalog file may hold. A catalog is read whole on its first use and kept in
    /// memory, and a front end loads a namespace whole; a file past this is split by feature into
    /// its own catalog, so no request pays for texts it doesn't show.
    /// </summary>
    internal const int MaxKeysPerFile = 300;

    [Fact]
    public void Every_Catalog_File_Stays_Within_The_Size_Limit()
    {
        var violations = new List<string>();
        foreach (var marker in DiscoverCatalogMarkers())
        {
            foreach (var culture in TranslationCatalog.CulturesOf(marker))
            {
                var count = OwnEntries(marker, culture)?.Count ?? 0;
                if (count > MaxKeysPerFile)
                {
                    violations.Add($"{culture}/{marker.Name}.json: {count} keys");
                }
            }
        }

        violations.ShouldBeEmpty(
            $"A catalog file holds at most {MaxKeysPerFile} keys; split it by feature into its own catalog. " +
            "Violations:\n  " + string.Join("\n  ", violations));
    }

    [Fact]
    public void Every_Catalog_File_Is_In_A_Language_The_Framework_Ships()
    {
        var violations = DiscoverCatalogMarkers()
            .SelectMany(marker => TranslationCatalog.CulturesOf(marker)
                .Where(culture => !SupportedCultures.Tags.Contains(culture))
                .Select(culture => $"{culture}/{marker.Name}.json"))
            .ToList();

        violations.ShouldBeEmpty(
            "A catalog file sits in a folder that is not a supported language (a typo such as 'sl-si' would never load). " +
            "Violations:\n  " + string.Join("\n  ", violations));
    }
}
