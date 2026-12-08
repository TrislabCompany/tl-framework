using FluentValidation;
using Trislab.Modules.Parties.Contracts.v1.Parties;

namespace Trislab.Modules.Parties.Features.v1.Parties.UpdateParty;

public sealed class UpdatePartyCommandValidator : AbstractValidator<UpdatePartyCommand>
{
    public UpdatePartyCommandValidator()
    {
        RuleFor(x => x.PartyId).NotEmpty();
        PartyRules.AddFieldRules(this, x => x.Name, x => x.Email, x => x.Phone, x => x.TaxNumber, x => x.AddressLine,
            x => x.PostalCode, x => x.City, x => x.CountryCode, x => x.Language);
    }
}
