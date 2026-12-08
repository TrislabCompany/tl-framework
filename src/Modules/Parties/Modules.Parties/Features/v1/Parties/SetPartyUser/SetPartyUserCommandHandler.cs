using Mediator;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyUser;

public sealed class SetPartyUserCommandHandler(PartiesDbContext dbContext, PartyChangeUnit changes)
    : ICommandHandler<SetPartyUserCommand, Guid>
{
    public async ValueTask<Guid> Handle(SetPartyUserCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await changes.SaveUpdatedAsync(async ct =>
        {
            var party = await dbContext.GetPartyAsync(command.PartyId, ct).ConfigureAwait(false);
            party.LinkUser(command.UserId);
            return party;
        }, cancellationToken).ConfigureAwait(false);
        return command.PartyId;
    }
}
