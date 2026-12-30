using Trislab.Framework.Core.Domain;

namespace TestHost;

/// <summary>
/// The 1:1 profile a module keeps for a party (ADR-012): keyed by the <c>PartyId</c> of the Parties module, with
/// the module's own field (<see cref="Nickname"/>). The party's data is read through <c>IPartyReader</c>, never
/// copied here or queried from the party tables.
/// </summary>
internal sealed class TestPartyProfile : AggregateRoot<Guid>
{
    public Guid PartyId => Id;
    public string Nickname { get; private set; } = default!;

    private TestPartyProfile() { }

    public static TestPartyProfile Create(Guid partyId, string nickname)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nickname);
        return new TestPartyProfile { Id = partyId, Nickname = nickname.Trim() };
    }

    public void Rename(string nickname)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nickname);
        Nickname = nickname.Trim();
    }
}
