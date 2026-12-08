using FluentValidation;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.GetParty;

public sealed class GetPartyQueryValidator : AbstractValidator<GetPartyQuery>
{
    public GetPartyQueryValidator()
    {
        RuleFor(x => x.PartyId).NotEmpty();
    }
}
