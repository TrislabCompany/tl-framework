using Trislab.Modules.Parties.Contracts.Dtos;

namespace Trislab.Modules.Parties.Contracts;

/// <summary>
/// How another module reads parties: by <c>PartyId</c>, in the tenant of the current request. A module never
/// queries the party tables. A deleted party is never returned.
/// </summary>
public interface IPartyReader
{
    /// <summary>The party, or null when it does not exist (or was deleted) in the current tenant.</summary>
    Task<PartyDto?> GetAsync(Guid partyId, CancellationToken cancellationToken = default);

    /// <summary>The parties that exist among <paramref name="partyIds"/>, in no particular order.</summary>
    Task<IReadOnlyList<PartyDto>> GetManyAsync(IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The ids of the parties whose name, e-mail or organization name contains <paramref name="search"/>,
    /// at most <paramref name="max"/> of them.
    /// </summary>
    Task<IReadOnlyList<Guid>> SearchIdsAsync(string search, int max, CancellationToken cancellationToken = default);

    /// <summary>
    /// The parties among <paramref name="partyIds"/> that must not be contacted. A module that sends mail or
    /// exports people leaves these out.
    /// </summary>
    Task<IReadOnlySet<Guid>> GetDoNotContactAsync(IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken = default);
}
