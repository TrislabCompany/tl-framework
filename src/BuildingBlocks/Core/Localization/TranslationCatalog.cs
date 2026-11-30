using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;

namespace Trislab.Framework.Core.Localization;

/// <summary>
/// Reads the JSON translation catalogs embedded in the framework's assemblies. A catalog is named
/// by its marker type (<c>IdentityResources</c>) and has one file per language,
/// <c>Localization/{culture}/{Marker}.json</c>, embedded as <c>i18n/{culture}/{Marker}.json</c>
/// (<c>src/Directory.Build.props</c>). A file is a flat JSON object of key and text, the i18next
/// layout of the front ends, with <c>{0}</c>-style placeholders. Each file is parsed once, on its
/// first use, and kept in memory for the life of the process.
/// </summary>
public static class TranslationCatalog
{
    /// <summary>The prefix of every embedded catalog's manifest name.</summary>
    public const string ResourcePrefix = "i18n/";

    private static readonly ConcurrentDictionary<Assembly, FrozenDictionary<string, string>> ResourceNames = new();
    private static readonly ConcurrentDictionary<(Type Marker, string Culture), FrozenDictionary<string, string>?> Loaded = new();

    /// <summary>The catalog's name: its marker's short name, also the namespace of its overrides.</summary>
    public static string NameOf(Type marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        return marker.Name;
    }

    /// <summary>
    /// The entries of one language's own file, without any fallback, or <c>null</c> when the
    /// catalog has no file for that language. Cached after the first read.
    /// </summary>
    public static FrozenDictionary<string, string>? Load(Type marker, string culture)
    {
        ArgumentNullException.ThrowIfNull(marker);
        ArgumentNullException.ThrowIfNull(culture);
        return Loaded.GetOrAdd((marker, culture), static key => Read(key.Marker, key.Culture));
    }

    /// <summary>True when the marker's assembly embeds a catalog file for it in the default language.</summary>
    public static bool Exists(Type marker) => Load(marker, SupportedCultures.Default) is not null;

    /// <summary>The cultures the marker's assembly embeds a file for.</summary>
    public static IReadOnlyList<string> CulturesOf(Type marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        var suffix = $"/{NameOf(marker)}.json";
        return [.. NamesOf(marker.Assembly).Keys
            .Where(name => name.EndsWith(suffix, StringComparison.Ordinal))
            .Select(name => name[ResourcePrefix.Length..^suffix.Length])
            .Order(StringComparer.Ordinal)];
    }

    private static FrozenDictionary<string, string>? Read(Type marker, string culture)
    {
        var wanted = $"{ResourcePrefix}{culture}/{NameOf(marker)}.json";
        if (!NamesOf(marker.Assembly).TryGetValue(wanted, out var manifestName)) return null;

        using var stream = marker.Assembly.GetManifestResourceStream(manifestName)
            ?? throw new InvalidOperationException($"Embedded catalog '{manifestName}' could not be opened.");
        var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidOperationException($"Embedded catalog '{manifestName}' is not a JSON object of strings.");
        return entries.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>
    /// The assembly's catalog resources, keyed by their name with forward slashes. MSBuild builds the
    /// logical name from the folder, so on Windows it carries a backslash.
    /// </summary>
    private static FrozenDictionary<string, string> NamesOf(Assembly assembly) =>
        ResourceNames.GetOrAdd(assembly, static a => a.GetManifestResourceNames()
            .Select(name => (Normalized: name.Replace('\\', '/'), Name: name))
            .Where(r => r.Normalized.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .ToFrozenDictionary(r => r.Normalized, r => r.Name, StringComparer.Ordinal));
}
