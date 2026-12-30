using Trislab.Framework.Core.Domain;

namespace Trislab.Modules.InvoiceDocuments.Domain;

/// <summary>
/// What InvoiceDocuments knows about a party that it invoices: a 1:1 profile keyed by the <c>PartyId</c> of the
/// Parties module (ADR-012). The name, address, tax number and e-mail live on the party and are read through
/// <c>IPartyReader</c>; an issued document keeps its own copy of them (<see cref="DocumentParty"/>).
/// </summary>
public sealed class CustomerProfile : AggregateRoot<Guid>
{
    /// <summary>The party this profile belongs to; the primary key of the profile.</summary>
    public Guid PartyId => Id;

    public string? Note { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }

    private CustomerProfile() { }

    public static CustomerProfile Create(Guid partyId, string? note)
    {
        if (partyId == Guid.Empty)
        {
            throw new ArgumentException("PartyId is required.", nameof(partyId));
        }

        return new CustomerProfile { Id = partyId, Note = Clean(note), CreatedAtUtc = DateTime.UtcNow };
    }

    public void Update(string? note)
    {
        Note = Clean(note);
        UpdatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>The details printed on a document, from the party as it is now.</summary>
    public static DocumentParty ToDocumentParty(Trislab.Modules.Parties.Contracts.Dtos.PartyDto party)
    {
        ArgumentNullException.ThrowIfNull(party);
        return new DocumentParty(
            party.Name,
            party.AddressLine ?? string.Empty,
            party.PostalCode ?? string.Empty,
            party.City ?? string.Empty,
            party.CountryCode ?? string.Empty,
            party.TaxNumber);
    }

    /// <summary>A party can be invoiced only when it has the address a document needs.</summary>
    public static bool HasInvoiceDetails(Trislab.Modules.Parties.Contracts.Dtos.PartyDto party)
    {
        ArgumentNullException.ThrowIfNull(party);
        return !string.IsNullOrWhiteSpace(party.AddressLine)
            && !string.IsNullOrWhiteSpace(party.PostalCode)
            && !string.IsNullOrWhiteSpace(party.City)
            && !string.IsNullOrWhiteSpace(party.CountryCode);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
