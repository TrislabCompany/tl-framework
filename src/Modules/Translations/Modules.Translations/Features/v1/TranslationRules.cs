using FluentValidation;
using Microsoft.Extensions.Localization;
using System.Text.RegularExpressions;
using Trislab.Framework.Core.Localization;
using Trislab.Modules.Translations.Domain;
using Trislab.Modules.Translations.Localization;

namespace Trislab.Modules.Translations.Features.v1;

/// <summary>The rules every request naming a language, namespace or key follows.</summary>
internal static partial class TranslationRules
{
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex NamespacePattern();

    public static IRuleBuilderOptions<T, string> ProductLanguage<T>(
        this IRuleBuilder<T, string> rule, ProductLanguages languages, IStringLocalizer<TranslationsResources> localizer) =>
        rule.Must(languages.Contains).WithMessage(_ => localizer["Translations.UnsupportedCulture"]);

    public static IRuleBuilderOptions<T, string> TranslationNamespace<T>(
        this IRuleBuilder<T, string> rule, IStringLocalizer<TranslationsResources> localizer) =>
        rule.Must(ns => ns is { Length: > 0 and <= TranslationOverride.NamespaceMaxLength } && NamespacePattern().IsMatch(ns))
            .WithMessage(_ => localizer["Translations.InvalidNamespace", TranslationOverride.NamespaceMaxLength]);
}
