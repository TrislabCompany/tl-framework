using Mediator;
using Microsoft.Extensions.Options;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Domain;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.CreateParty;

public sealed class CreatePartyCommandHandler(
    PartiesDbContext dbContext,
    PartyChangeUnit changes,
    IOptions<PartiesOptions> options)
    : ICommandHandler<CreatePartyCommand, Guid>
{
    public async ValueTask<Guid> Handle(CreatePartyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var settings = options.Value;
        if ((command.Kind == PartyKind.Person && !settings.AllowPersons)
            || (command.Kind == PartyKind.Organization && !settings.AllowOrganizations))
        {
            throw PartyErrors.KindNotAllowed();
        }

        if (command.Kind == PartyKind.Organization && command.OrganizationId is not null)
        {
            throw PartyErrors.OrganizationCannotHaveOrganization();
        }

        if (command.OrganizationId is { } organizationId)
        {
            await dbContext.EnsureOrganizationAsync(organizationId, cancellationToken).ConfigureAwait(false);
        }

        if (!command.AllowDuplicate)
        {
            var duplicates = await dbContext.FindDuplicatesAsync(command.Email, command.TaxNumber, null, cancellationToken).ConfigureAwait(false);
            if (duplicates.Count > 0)
            {
                throw PartyErrors.DuplicateParty(duplicates.Select(d => d.Id).ToList());
            }
        }

        var party = Party.Create(
            command.Kind, command.Name, command.Email, command.Phone, command.TaxNumber, command.AddressLine,
            command.PostalCode, command.City, command.CountryCode, command.Language, command.OrganizationId);
        await changes.SaveUpdatedAsync(_ =>
        {
            dbContext.Parties.Add(party);
            return Task.FromResult(party);
        }, cancellationToken).ConfigureAwait(false);
        return party.Id;
    }
}
