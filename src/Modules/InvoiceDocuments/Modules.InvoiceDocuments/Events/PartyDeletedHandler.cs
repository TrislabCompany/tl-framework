using Microsoft.EntityFrameworkCore;
using Trislab.Framework.Eventing.Abstractions;
using Trislab.Modules.InvoiceDocuments.Data;
using Trislab.Modules.Parties.Contracts.Events;

namespace Trislab.Modules.InvoiceDocuments.Events;

/// <summary>
/// Removes the invoice profile of a party that was deleted in Parties. Documents keep their own copy of the
/// customer's details, so nothing already issued changes. Safe to run twice.
/// </summary>
public sealed class PartyDeletedHandler(InvoiceDocumentsDbContext dbContext)
    : IIntegrationEventHandler<PartyDeletedIntegrationEvent>
{
    public async Task HandleAsync(PartyDeletedIntegrationEvent @event, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(@event);

        var profile = await dbContext.CustomerProfiles.FirstOrDefaultAsync(c => c.Id == @event.PartyId, ct).ConfigureAwait(false);
        if (profile is null)
        {
            return;
        }

        dbContext.CustomerProfiles.Remove(profile);
        await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
