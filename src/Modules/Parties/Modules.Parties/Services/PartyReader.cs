using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.Dtos;
using Trislab.Modules.Parties.Data;

namespace Trislab.Modules.Parties.Services;

/// <summary>
/// <see cref="IPartyReader"/>: how other modules read parties. The context filters by tenant and hides deleted
/// parties, so a caller only ever sees its own tenant's live parties.
/// </summary>
internal sealed class PartyReader(PartiesDbContext db) : IPartyReader
{
    public async Task<PartyDto?> GetAsync(Guid partyId, CancellationToken cancellationToken = default)
    {
        var many = await GetManyAsync([partyId], cancellationToken).ConfigureAwait(false);
        return many.Count == 0 ? null : many[0];
    }

    public async Task<IReadOnlyList<PartyDto>> GetManyAsync(IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(partyIds);
        if (partyIds.Count == 0)
        {
            return [];
        }

        var ids = partyIds.Distinct().ToList();
        var rows = await db.Parties.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await db.ToDtosAsync(rows, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> SearchIdsAsync(string search, int max, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(search);
        if (string.IsNullOrWhiteSpace(search) || max <= 0)
        {
            return [];
        }

        return await db.Parties.AsNoTracking()
            .Search(search)
            .OrderBy(p => p.Name)
            .Select(p => p.Id)
            .Take(Math.Min(max, 1000))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlySet<Guid>> GetDoNotContactAsync(IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(partyIds);
        if (partyIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = partyIds.Distinct().ToList();
        var blocked = await db.Parties.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.DoNotContact)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return blocked.ToHashSet();
    }
}
