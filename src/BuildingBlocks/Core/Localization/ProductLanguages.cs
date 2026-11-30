using System.Collections.Frozen;

namespace Trislab.Framework.Core.Localization;

/// <summary>
/// The languages this product offers, read once at start from <see cref="TrislabLocalizationOptions"/>
/// and registered as a singleton by <c>AddTrislabLocalization</c>. Inject it wherever a language tag
/// is checked (the culture providers, the <c>User.Locale</c> validator).
/// </summary>
public sealed class ProductLanguages
{
    public ProductLanguages(IEnumerable<string> tags, string defaultCulture)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultCulture);
        Tags = tags.ToFrozenSet(StringComparer.Ordinal);
        Default = defaultCulture;
    }

    /// <summary>The framework's own languages with en-US as the default: what a product gets with no setting.</summary>
    public static ProductLanguages FrameworkDefault { get; } = new(SupportedCultures.Tags, SupportedCultures.Default);

    /// <summary>The specific tags offered. Ordinal: a wrong-case tag is a client bug, not a variant.</summary>
    public FrozenSet<string> Tags { get; }

    /// <summary>The language of a request that asks for none of <see cref="Tags"/>.</summary>
    public string Default { get; }

    public bool Contains(string? tag) => !string.IsNullOrWhiteSpace(tag) && Tags.Contains(tag);
}
