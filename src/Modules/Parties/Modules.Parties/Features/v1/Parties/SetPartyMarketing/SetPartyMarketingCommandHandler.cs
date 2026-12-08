using Mediator;
using Microsoft.Extensions.Options;
using Trislab.Framework.Core.Context;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.v1.Parties;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Services;

namespace Trislab.Modules.Parties.Features.v1.Parties.SetPartyMarketing;

public sealed class SetPartyMarketingCommandHandler(
    PartiesDbContext dbContext,
    PartyChangeUnit changes,
    ICurrentUser currentUser,
    IOptions<PartiesOptions> options)
    : ICommandHandler<SetPartyMarketingCommand, Guid>
{
    public async ValueTask<Guid> Handle(SetPartyMarketingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!options.Value.MarketingFieldsEnabled)
        {
            throw PartyErrors.MarketingFieldsDisabled();
        }

        await changes.SaveUpdatedAsync(async ct =>
        {
            var party = await dbContext.GetPartyAsync(command.PartyId, ct).ConfigureAwait(false);
            party.SetMarketing(command.Source, command.LegalBasisNote, command.MarketingStatus,
                currentUser.IsAuthenticated() ? currentUser.GetUserId().ToString() : null);
            return party;
        }, cancellationToken).ConfigureAwait(false);
        return command.PartyId;
    }
}
