using FluentValidation;

namespace Trislab.Modules.Parties.Features.v1.Parties;

/// <summary>Field rules shared by the create and update validators.</summary>
internal static class PartyRules
{
    public static void AddFieldRules<T>(
        AbstractValidator<T> v,
        Func<T, string> name, Func<T, string?> email, Func<T, string?> phone, Func<T, string?> taxNumber,
        Func<T, string?> addressLine, Func<T, string?> postalCode, Func<T, string?> city,
        Func<T, string?> countryCode, Func<T, string?> language)
    {
        ArgumentNullException.ThrowIfNull(v);
        v.RuleFor(x => name(x)).NotEmpty().MaximumLength(200);
        v.RuleFor(x => email(x)).EmailAddress().MaximumLength(254).When(x => !string.IsNullOrWhiteSpace(email(x)));
        v.RuleFor(x => phone(x)).MaximumLength(40);
        v.RuleFor(x => taxNumber(x)).MaximumLength(32);
        v.RuleFor(x => addressLine(x)).MaximumLength(200);
        v.RuleFor(x => postalCode(x)).MaximumLength(20);
        v.RuleFor(x => city(x)).MaximumLength(100);
        v.RuleFor(x => countryCode(x)).Length(2).When(x => !string.IsNullOrWhiteSpace(countryCode(x)));
        v.RuleFor(x => language(x)).MaximumLength(10);
    }
}
