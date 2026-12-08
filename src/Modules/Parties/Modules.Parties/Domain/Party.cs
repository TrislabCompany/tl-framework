using Trislab.Framework.Core.Domain;
using Trislab.Modules.Parties.Contracts;

namespace Trislab.Modules.Parties.Domain;

/// <summary>
/// A natural or a legal person the tenant deals with. Small on purpose: what a product knows about a party
/// beyond this lives in a profile in the product's own module, keyed by this <see cref="BaseEntity{TId}.Id"/>
/// (the <c>PartyId</c>).
/// </summary>
public sealed class Party : AggregateRoot<Guid>, ISoftDeletable
{
    public PartyKind Kind { get; private set; }
    public string Name { get; private set; } = default!;
    public string? Email { get; private set; }

    /// <summary>The e-mail upper-cased for comparison, for the duplicate check and the search.</summary>
    public string? EmailKey { get; private set; }
    public string? Phone { get; private set; }
    public string? TaxNumber { get; private set; }

    /// <summary>The tax number in upper case without spaces or dashes, for the duplicate check.</summary>
    public string? TaxNumberKey { get; private set; }
    public string? AddressLine { get; private set; }
    public string? PostalCode { get; private set; }
    public string? City { get; private set; }

    /// <summary>ISO 3166-1 alpha-2, upper case.</summary>
    public string? CountryCode { get; private set; }

    /// <summary>The language to write to the party in, a culture name such as <c>sl-SI</c>.</summary>
    public string? Language { get; private set; }

    /// <summary>The legal person a natural person belongs to; always null for a legal person.</summary>
    public Guid? OrganizationId { get; private set; }

    public string? Source { get; private set; }
    public string? LegalBasisNote { get; private set; }
    public MarketingStatus MarketingStatus { get; private set; }
    public DateTime? MarketingStatusSetOnUtc { get; private set; }
    public string? MarketingStatusSetBy { get; private set; }

    public bool DoNotContact { get; private set; }
    public DateTime? DoNotContactOnUtc { get; private set; }
    public string? DoNotContactReason { get; private set; }

    /// <summary>The user account of this person, when they have one.</summary>
    public string? UserId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }

    public bool IsDeleted { get; private set; }
    public DateTimeOffset? DeletedOnUtc { get; private set; }
    public string? DeletedBy { get; private set; }

    private Party() { }

    public static Party Create(
        PartyKind kind, string name, string? email, string? phone, string? taxNumber, string? addressLine,
        string? postalCode, string? city, string? countryCode, string? language, Guid? organizationId)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        var party = new Party { Id = Guid.CreateVersion7(), Kind = kind, CreatedAtUtc = DateTime.UtcNow };
        party.Apply(name, email, phone, taxNumber, addressLine, postalCode, city, countryCode, language, organizationId);
        return party;
    }

    public void Update(
        string name, string? email, string? phone, string? taxNumber, string? addressLine,
        string? postalCode, string? city, string? countryCode, string? language, Guid? organizationId)
    {
        Apply(name, email, phone, taxNumber, addressLine, postalCode, city, countryCode, language, organizationId);
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void SetMarketing(string? source, string? legalBasisNote, MarketingStatus status, string? setBy)
    {
        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        Source = Clean(source);
        LegalBasisNote = Clean(legalBasisNote);
        if (status != MarketingStatus)
        {
            MarketingStatus = status;
            MarketingStatusSetOnUtc = DateTime.UtcNow;
            MarketingStatusSetBy = setBy;
        }

        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void SetDoNotContact(bool doNotContact, string? reason)
    {
        if (doNotContact)
        {
            DoNotContact = true;
            DoNotContactOnUtc = DateTime.UtcNow;
            DoNotContactReason = Clean(reason);
        }
        else
        {
            DoNotContact = false;
            DoNotContactOnUtc = null;
            DoNotContactReason = null;
        }

        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void LinkUser(string? userId)
    {
        UserId = Clean(userId);
        UpdatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>A person leaves the legal person that was deleted.</summary>
    public void LeaveOrganization()
    {
        OrganizationId = null;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Delete(string? deletedBy)
    {
        if (IsDeleted)
        {
            return;
        }

        IsDeleted = true;
        DeletedOnUtc = DateTimeOffset.UtcNow;
        DeletedBy = deletedBy;
    }

    public static string? NormalizeEmail(string? email)
        => string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToUpperInvariant();

    public static string? NormalizeTaxNumber(string? taxNumber)
    {
        if (string.IsNullOrWhiteSpace(taxNumber))
        {
            return null;
        }

        var key = new string(taxNumber.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return key.Length == 0 ? null : key;
    }

    private void Apply(
        string name, string? email, string? phone, string? taxNumber, string? addressLine,
        string? postalCode, string? city, string? countryCode, string? language, Guid? organizationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (Kind == PartyKind.Organization && organizationId is not null)
        {
            throw new ArgumentException("A legal person cannot belong to a legal person.", nameof(organizationId));
        }

        Name = name.Trim();
        Email = Clean(email);
        EmailKey = NormalizeEmail(email);
        Phone = Clean(phone);
        TaxNumber = Clean(taxNumber);
        TaxNumberKey = NormalizeTaxNumber(taxNumber);
        AddressLine = Clean(addressLine);
        PostalCode = Clean(postalCode);
        City = Clean(city);
        CountryCode = string.IsNullOrWhiteSpace(countryCode) ? null : countryCode.Trim().ToUpperInvariant();
        Language = Clean(language);
        OrganizationId = organizationId;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
