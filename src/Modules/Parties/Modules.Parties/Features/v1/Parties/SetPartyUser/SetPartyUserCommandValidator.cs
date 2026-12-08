using FluentValidation;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyUser;

public sealed class SetPartyUserCommandValidator : AbstractValidator<SetPartyUserCommand>
{
    public SetPartyUserCommandValidator()
    {
        RuleFor(x => x.PartyId).NotEmpty();
        RuleFor(x => x.UserId).MaximumLength(64);
    }
}
