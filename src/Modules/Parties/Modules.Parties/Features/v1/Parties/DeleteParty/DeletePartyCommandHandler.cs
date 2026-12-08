using Mediator;
using Microsoft.EntityFrameworkCore;
using Trislab.Framework.Core.Context;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.DeleteParty;

public sealed class DeletePartyCommandHandler(PartiesDbContext dbContext, PartyChangeUnit changes, ICurrentUser currentUser)
    : ICommandHandler<DeletePartyCommand, Guid>
{
    public async ValueTask<Guid> Handle(DeletePartyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await changes.SaveDeletedAsync(async ct =>
        {
            var party = await dbContext.GetPartyAsync(command.PartyId, ct).ConfigureAwait(false);
            if (party.Kind == PartyKind.Organization)
            {
                // The people of a deleted legal person stay, without it.
                var people = await dbContext.Parties.Where(p => p.OrganizationId == party.Id).ToListAsync(ct).ConfigureAwait(false);
                foreach (var person in people)
                {
                    person.LeaveOrganization();
                }
            }

            party.Delete(currentUser.IsAuthenticated() ? currentUser.GetUserId().ToString() : null);
            return party;
        }, cancellationToken).ConfigureAwait(false);
        return command.PartyId;
    }
}
