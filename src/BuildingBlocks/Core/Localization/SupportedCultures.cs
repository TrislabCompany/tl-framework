using System.Collections.Frozen;

namespace Trislab.Framework.Core.Localization;

/// <summary>Canonical set of cultures the platform supports for user-facing localization.</summary>
public static class SupportedCultures
{
    /// <summary>Guaranteed ultimate fallback culture, served by the neutral (un-suffixed) catalog.</summary>
    public const string Default = "en-US";

    /// <summary>
    /// The languages the framework's own catalogs ship in, every key in each (<c>CatalogParityTests</c>), and
    /// the languages a product offers when <c>LocalizationOptions:Languages</c> is not set
    /// (<see cref="TrislabLocalizationOptions"/>, <see cref="ProductLanguages"/>).
    /// Deliberately specific-only, with no neutral entries: every catalog is named for a specific
    /// culture (<c>Localization/sl-SI/&lt;Marker&gt;.json</c>), matching the front-end catalogs. A request asking for a bare
    /// <c>sl</c>, or for an unsupported variant like <c>en-GB</c>, therefore resolves to the default
    /// language rather than being silently served another variant's strings. The framework ships a new
    /// language by adding its specific tag here plus a <c>Localization/{tag}/&lt;Marker&gt;.json</c> per catalog.
    /// Frozen rather than an array: a public static array is writable by any caller, and the
    /// whitelist a validator and a culture provider both trust cannot be a mutable global.
    /// Ordinal on purpose — a wrong-case tag is a client bug, not a variant.
    /// </summary>
    public static readonly FrozenSet<string> Tags =
        new[] { "en-US", "sl-SI" }.ToFrozenSet(StringComparer.Ordinal);
}
