using FluentValidation;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.FindPartyDuplicates;

public sealed class FindPartyDuplicatesQueryValidator : AbstractValidator<FindPartyDuplicatesQuery>
{
    public FindPartyDuplicatesQueryValidator()
    {
        RuleFor(x => x.Email).MaximumLength(254);
        RuleFor(x => x.TaxNumber).MaximumLength(32);
    }
}
