using FluentValidation;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyMarketing;

public sealed class SetPartyMarketingCommandValidator : AbstractValidator<SetPartyMarketingCommand>
{
    public SetPartyMarketingCommandValidator()
    {
        RuleFor(x => x.PartyId).NotEmpty();
        RuleFor(x => x.MarketingStatus).IsInEnum();
        RuleFor(x => x.Source).MaximumLength(200);
        RuleFor(x => x.LegalBasisNote).MaximumLength(1000);
    }
}
