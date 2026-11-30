namespace Trislab.Framework.Core.Localization;

/// <summary>
/// Texts a product changes at run time without a release, by language, catalog (namespace) and key.
/// The localizer asks it first. <see cref="Find"/> is synchronous, because
/// <c>IStringLocalizer</c> is: it answers from what <see cref="LoadAsync"/> last loaded, which the
/// localization middleware calls once per request. Without the Translations module there are no
/// overrides (<see cref="NoTranslationOverrides"/>).
/// </summary>
public interface ITranslationOverrides
{
    /// <summary>Makes the current overrides available to <see cref="Find"/>; cheap when they are cached.</summary>
    ValueTask LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>The override of one key, or <c>null</c> when the product hasn't changed it.</summary>
    string? Find(string culture, string catalog, string key);
}

/// <summary>The default when no module provides overrides: every text comes from its catalog file.</summary>
public sealed class NoTranslationOverrides : ITranslationOverrides
{
    public ValueTask LoadAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public string? Find(string culture, string catalog, string key) => null;
}
