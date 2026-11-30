using System.Globalization;
using Microsoft.Extensions.Localization;
using Trislab.Framework.Core.Localization;

namespace Trislab.Framework.Web.Localization;

/// <summary>
/// Creates the localizer of a catalog marker. Registered as a singleton in place of the resx
/// factory; the catalogs themselves are cached by <see cref="TranslationCatalog"/>.
/// </summary>
internal sealed class JsonStringLocalizerFactory(ITranslationOverrides overrides) : IStringLocalizerFactory
{
    public IStringLocalizer Create(Type resourceSource)
    {
        ArgumentNullException.ThrowIfNull(resourceSource);
        return new JsonStringLocalizer(resourceSource, overrides);
    }

    public IStringLocalizer Create(string baseName, string location) =>
        throw new NotSupportedException("Translation catalogs are named by their marker type; use Create(Type).");
}

/// <summary>
/// Resolves a key under <see cref="CultureInfo.CurrentUICulture"/>: the product's override first, then
/// the language's own catalog file, then its parent cultures, then en-US (override, then file). A key
/// in none of them renders as the key itself with <see cref="LocalizedString.ResourceNotFound"/> set,
/// which <c>GlobalExceptionHandler</c> treats as "use the English exception message".
/// </summary>
internal sealed class JsonStringLocalizer(Type marker, ITranslationOverrides overrides) : IStringLocalizer
{
    private readonly string _catalog = TranslationCatalog.NameOf(marker);

    public LocalizedString this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);
            var value = Resolve(name);
            return new LocalizedString(name, value ?? name, resourceNotFound: value is null, searchedLocation: marker.FullName);
        }
    }

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);

            // CurrentCulture is invariant in a request (AddTrislabLocalization), so arguments never take a
            // per-request format; see localization.md on culture-insensitive placeholder arguments.
            // An override that can't take these arguments (a stray brace, a placeholder the call doesn't
            // pass) falls back to the catalog files, so one bad override never breaks the feature using it.
            var value = Resolve(name, useOverrides: true);
            if (value is not null && TryFormat(value, arguments, out var text))
            {
                return new LocalizedString(name, text, resourceNotFound: false, searchedLocation: marker.FullName);
            }

            var fileValue = Resolve(name, useOverrides: false);
            if (fileValue is null)
            {
                return new LocalizedString(name, name, resourceNotFound: true, searchedLocation: marker.FullName);
            }

            // A malformed catalog file still throws, as before: the key tests catch it at build time.
            return new LocalizedString(name, string.Format(CultureInfo.CurrentCulture, fileValue, arguments), resourceNotFound: false, searchedLocation: marker.FullName);
        }
    }

    private static bool TryFormat(string format, object[] arguments, out string text)
    {
        try
        {
            text = string.Format(CultureInfo.CurrentCulture, format, arguments);
            return true;
        }
        catch (FormatException)
        {
            text = format;
            return false;
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // Without parents: the UI culture's own file, or en-US for the invariant culture (a background job).
        var chain = Chain();
        var cultures = includeParentCultures ? chain : chain.Take(1);
        foreach (var key in cultures.SelectMany(culture => TranslationCatalog.Load(marker, culture)?.Keys ?? []).Where(seen.Add))
        {
            yield return this[key];
        }
    }

    private string? Resolve(string key, bool useOverrides = true)
    {
        foreach (var culture in Chain())
        {
            var value = useOverrides ? overrides.Find(culture, _catalog, key) : null;
            if (value is not null) return value;

            if (TranslationCatalog.Load(marker, culture)?.TryGetValue(key, out value) == true) return value;
        }

        return null;
    }

    /// <summary>The UI culture, its parents (none for the specific tags the API negotiates), then en-US.</summary>
    private static List<string> Chain()
    {
        var chain = new List<string>(3);
        for (var culture = CultureInfo.CurrentUICulture; !string.IsNullOrEmpty(culture.Name); culture = culture.Parent)
        {
            chain.Add(culture.Name);
        }

        if (!chain.Contains(SupportedCultures.Default, StringComparer.Ordinal))
        {
            chain.Add(SupportedCultures.Default);
        }

        return chain;
    }
}
