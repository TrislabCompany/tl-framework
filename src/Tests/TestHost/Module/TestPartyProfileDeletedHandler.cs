using Microsoft.EntityFrameworkCore;
using Trislab.Framework.Eventing.Abstractions;
using Trislab.Modules.Parties.Contracts.Events;

namespace TestHost;

/// <summary>Removes the profile of a party that was deleted: the pattern every module with a profile follows.</summary>
internal sealed class TestPartyProfileDeletedHandler(TestDbContext db)
    : IIntegrationEventHandler<PartyDeletedIntegrationEvent>
{
    public async Task HandleAsync(PartyDeletedIntegrationEvent @event, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(@event);

        var profile = await db.PartyProfiles.FirstOrDefaultAsync(p => p.Id == @event.PartyId, ct).ConfigureAwait(false);
        if (profile is null)
        {
            return;
        }

        db.PartyProfiles.Remove(profile);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
