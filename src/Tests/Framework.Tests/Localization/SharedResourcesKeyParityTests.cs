using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Framework.Tests.Localization;

// A sl-SI entry is optional: a key the .sl-SI catalog lacks falls back to English at runtime, so a
// contributor never has to write Slovenian. What fails is a sl-SI key the neutral catalog does not
// have (left behind by a rename or delete, it never resolves) and a translation whose placeholders
// drift. Enumerates each culture's own embedded catalog (includeParentCultures: false).
public sealed class SharedResourcesKeyParityTests
{
    private static List<string> KeysFor(string culture) =>
        EntriesFor(culture).Select(e => e.Key).ToList();

    private static Dictionary<string, string> EntriesFor(string culture)
    {
        var localizer = SharedResourcesLocalizerFactory.Create();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = culture.Length == 0
                ? CultureInfo.InvariantCulture
                : new CultureInfo(culture);
            return localizer.GetAllStrings(includeParentCultures: false)
                .ToDictionary(s => s.Name, s => s.Value, StringComparer.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // {0}, {1:N2}, {0,-10} — the index is what has to match; alignment and format do not.
    private static readonly Regex PlaceholderPattern = new(@"\{(\d+)(?:[,:][^}]*)?\}", RegexOptions.Compiled);

    private static string PlaceholderSignature(string value) =>
        string.Join(
            ",",
            PlaceholderPattern.Matches(value)
                .Select(m => m.Groups[1].Value)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(i => int.Parse(i, CultureInfo.InvariantCulture)));

    [Fact]
    public void Every_slSI_key_exists_in_the_neutral_catalog()
    {
        var neutral = KeysFor(string.Empty);   // en-US/SharedResources.json (English / fallback)
        var sl = KeysFor("sl-SI");                 // sl-SI/SharedResources.json

        neutral.ShouldNotBeEmpty();
        sl.Except(neutral, StringComparer.Ordinal)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ShouldBeEmpty();
    }

    // Matching keys are not enough. A translation that drops {0}, or renumbers it, either
    // swallows the argument or throws FormatException at the point the message is built —
    // and neither shows up as a missing key.
    [Fact]
    public void Neutral_and_slSI_messages_take_the_same_arguments()
    {
        var neutral = EntriesFor(string.Empty);
        var sl = EntriesFor("sl-SI");

        var divergent = neutral
            .Where(entry => sl.ContainsKey(entry.Key))
            .Select(entry => new
            {
                entry.Key,
                Neutral = PlaceholderSignature(entry.Value),
                SlSI = PlaceholderSignature(sl[entry.Key]),
            })
            .Where(x => !string.Equals(x.Neutral, x.SlSI, StringComparison.Ordinal))
            .Select(x => $"{x.Key}: neutral [{x.Neutral}] vs sl-SI [{x.SlSI}]")
            .ToList();

        divergent.ShouldBeEmpty();
    }
}
