using Mediator;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.UpdateParty;

public sealed class UpdatePartyCommandHandler(PartiesDbContext dbContext, PartyChangeUnit changes)
    : ICommandHandler<UpdatePartyCommand, Guid>
{
    public async ValueTask<Guid> Handle(UpdatePartyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await changes.SaveUpdatedAsync(async ct =>
        {
            var party = await dbContext.GetPartyAsync(command.PartyId, ct).ConfigureAwait(false);
            if (party.Kind == PartyKind.Organization && command.OrganizationId is not null)
            {
                throw PartyErrors.OrganizationCannotHaveOrganization();
            }

            if (command.OrganizationId is { } organizationId)
            {
                await dbContext.EnsureOrganizationAsync(organizationId, ct).ConfigureAwait(false);
            }

            if (!command.AllowDuplicate)
            {
                var duplicates = await dbContext.FindDuplicatesAsync(command.Email, command.TaxNumber, party.Id, ct).ConfigureAwait(false);
                if (duplicates.Count > 0)
                {
                    throw PartyErrors.DuplicateParty(duplicates.Select(d => d.Id).ToList());
                }
            }

            party.Update(
                command.Name, command.Email, command.Phone, command.TaxNumber, command.AddressLine,
                command.PostalCode, command.City, command.CountryCode, command.Language, command.OrganizationId);
            return party;
        }, cancellationToken).ConfigureAwait(false);
        return command.PartyId;
    }
}
