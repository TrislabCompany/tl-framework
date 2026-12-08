using FluentValidation;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.CreateParty;

public sealed class CreatePartyCommandValidator : AbstractValidator<CreatePartyCommand>
{
    public CreatePartyCommandValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        PartyRules.AddFieldRules(this, x => x.Name, x => x.Email, x => x.Phone, x => x.TaxNumber, x => x.AddressLine,
            x => x.PostalCode, x => x.City, x => x.CountryCode, x => x.Language);
    }
}
