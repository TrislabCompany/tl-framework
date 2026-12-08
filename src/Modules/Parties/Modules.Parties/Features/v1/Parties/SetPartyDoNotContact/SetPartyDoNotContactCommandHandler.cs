using Mediator;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyDoNotContact;

public sealed class SetPartyDoNotContactCommandHandler(PartiesDbContext dbContext, PartyChangeUnit changes)
    : ICommandHandler<SetPartyDoNotContactCommand, Guid>
{
    public async ValueTask<Guid> Handle(SetPartyDoNotContactCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await changes.SaveUpdatedAsync(async ct =>
        {
            var party = await dbContext.GetPartyAsync(command.PartyId, ct).ConfigureAwait(false);
            party.SetDoNotContact(command.DoNotContact, command.Reason);
            return party;
        }, cancellationToken).ConfigureAwait(false);
        return command.PartyId;
    }
}
