using System.Globalization;

namespace Trislab.Framework.Core.Localization;

/// <summary>
/// The product's languages, from the configuration section <c>LocalizationOptions</c>: the one
/// setting that says which languages a product offers. The API negotiates only these, a user may
/// store only one of them as <c>User.Locale</c>, and a language the framework doesn't ship
/// (<see cref="SupportedCultures.Tags"/>) needs the product's own catalog files, or its texts fall
/// back to English.
/// </summary>
public sealed class TrislabLocalizationOptions
{
    /// <summary>The configuration section.</summary>
    public const string Section = "LocalizationOptions";

    /// <summary>The language a request gets when it asks for none the product offers. Default en-US.</summary>
    public string DefaultCulture { get; set; } = SupportedCultures.Default;

    /// <summary>The specific tags the product offers (<c>sl-SI</c>, never a bare <c>sl</c>). Default: every language the framework ships.</summary>
    public IList<string> Languages { get; } = [];

    /// <summary>
    /// The languages, checked: specific culture tags only, en-US always among them (it is the terminal
    /// fallback every catalog is complete in), and the default one of them. Throws on a wrong setting,
    /// so a typo stops the host at start instead of serving the wrong language.
    /// </summary>
    public IReadOnlyList<string> Validated()
    {
        var languages = Languages.Count == 0
            ? [.. SupportedCultures.Tags.Order(StringComparer.Ordinal)]
            : Languages.Distinct(StringComparer.Ordinal).ToList();

        foreach (var tag in languages)
        {
            CultureInfo culture;
            try
            {
                culture = CultureInfo.GetCultureInfo(tag, predefinedOnly: true);
            }
            catch (CultureNotFoundException ex)
            {
                throw new InvalidOperationException($"{Section}:Languages lists '{tag}', which is not a culture.", ex);
            }

            if (culture.IsNeutralCulture || !string.Equals(culture.Name, tag, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"{Section}:Languages lists '{tag}'; use a specific tag in its canonical form, such as 'sl-SI'.");
            }
        }

        if (!languages.Contains(SupportedCultures.Default, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"{Section}:Languages must include {SupportedCultures.Default}, the fallback language.");
        }

        if (!languages.Contains(DefaultCulture, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"{Section}:DefaultCulture '{DefaultCulture}' is not one of {Section}:Languages.");
        }

        return languages;
    }
}
