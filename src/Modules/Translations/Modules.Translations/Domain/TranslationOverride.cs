using Trislab.Framework.Core.Domain;

namespace Trislab.Modules.Translations.Domain;

/// <summary>
/// A text the product changed without a release: in <see cref="Culture"/>, the key <see cref="Key"/> of
/// the namespace <see cref="Namespace"/> reads <see cref="Value"/>. One row per (culture, namespace, key).
/// <see cref="IGlobalEntity"/>: the overrides belong to the product, the same for every tenant.
/// </summary>
public sealed class TranslationOverride : BaseEntity<Guid>, IGlobalEntity
{
    public const int CultureMaxLength = 16;
    public const int NamespaceMaxLength = 64;
    public const int KeyMaxLength = 200;
    public const int ValueMaxLength = 4000;

    public string Culture { get; private set; } = default!;
    public string Namespace { get; private set; } = default!;
    public string Key { get; private set; } = default!;
    public string Value { get; private set; } = default!;
    public DateTime UpdatedAtUtc { get; private set; }

    private TranslationOverride() { }

    public static TranslationOverride Create(string culture, string @namespace, string key, string value, DateTime nowUtc) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Culture = culture,
            Namespace = @namespace,
            Key = key,
            Value = value,
            UpdatedAtUtc = nowUtc,
        };

    public void Change(string value, DateTime nowUtc)
    {
        Value = value;
        UpdatedAtUtc = nowUtc;
    }
}
