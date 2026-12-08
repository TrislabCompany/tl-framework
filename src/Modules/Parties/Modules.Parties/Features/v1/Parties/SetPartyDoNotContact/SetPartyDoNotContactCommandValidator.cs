using FluentValidation;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyDoNotContact;

public sealed class SetPartyDoNotContactCommandValidator : AbstractValidator<SetPartyDoNotContactCommand>
{
    public SetPartyDoNotContactCommandValidator()
    {
        RuleFor(x => x.PartyId).NotEmpty();
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}
