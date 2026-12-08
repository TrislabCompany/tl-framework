using Finbuckle.MultiTenant.Abstractions;
using Microsoft.EntityFrameworkCore;
using Trislab.Framework.Eventing.Abstractions;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Parties.Contracts.Events;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Domain;

namespace Trislab.Modules.Parties.Services;

/// <summary>
/// Saves a change and writes its integration event to the outbox in one transaction, inside the context's
/// execution strategy, so an event is sent if and only if the change is stored.
/// </summary>
public sealed class PartyChangeUnit(PartiesDbContext db, IOutboxWriter outbox, ITenantAccessor tenantAccessor)
{
    public Task SaveUpdatedAsync(Func<CancellationToken, Task<Party>> change, CancellationToken ct)
        => RunAsync(async token =>
        {
            var party = await change(token).ConfigureAwait(false);
            await db.SaveChangesAsync(token).ConfigureAwait(false);
            await outbox.AddAsync(new PartyUpdatedIntegrationEvent(
                Guid.NewGuid(), DateTime.UtcNow, tenantAccessor.TenantInfo?.Id, Guid.NewGuid().ToString(),
                "Parties", party.Id, party.Kind, party.Name), token).ConfigureAwait(false);
        }, ct);

    public Task SaveDeletedAsync(Func<CancellationToken, Task<Party>> change, CancellationToken ct)
        => RunAsync(async token =>
        {
            var party = await change(token).ConfigureAwait(false);
            await db.SaveChangesAsync(token).ConfigureAwait(false);
            await outbox.AddAsync(new PartyDeletedIntegrationEvent(
                Guid.NewGuid(), DateTime.UtcNow, tenantAccessor.TenantInfo?.Id, Guid.NewGuid().ToString(),
                "Parties", party.Id), token).ConfigureAwait(false);
        }, ct);

    private async Task RunAsync(Func<CancellationToken, Task> body, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async token =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            await body(token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }
}
