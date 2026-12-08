using System.ComponentModel.DataAnnotations;

namespace Trislab.Modules.Parties;

/// <summary>
/// What a product switches on for its parties (section <c>PartiesOptions</c>). The defaults suit a product that
/// keeps people and companies and does no marketing.
/// </summary>
public sealed class PartiesOptions : IValidatableObject
{
    /// <summary>Shows and accepts source, legal-basis note and marketing status (a CRM does, a law office does not).</summary>
    public bool MarketingFieldsEnabled { get; set; }

    /// <summary>Natural persons can be created.</summary>
    public bool AllowPersons { get; set; } = true;

    /// <summary>Legal persons can be created.</summary>
    public bool AllowOrganizations { get; set; } = true;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!AllowPersons && !AllowOrganizations)
        {
            yield return new ValidationResult(
                "PartiesOptions: at least one of AllowPersons and AllowOrganizations must be true.",
                [nameof(AllowPersons), nameof(AllowOrganizations)]);
        }
    }
}
