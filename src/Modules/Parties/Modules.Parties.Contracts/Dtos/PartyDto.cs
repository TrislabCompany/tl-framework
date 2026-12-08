namespace Trislab.Modules.Parties.Contracts.Dtos;

/// <summary>
/// A party as other modules and the client see it. <c>Id</c> is the <c>PartyId</c> every profile is keyed by.
/// </summary>
public sealed record PartyDto(
    Guid Id,
    PartyKind Kind,
    string Name,
    string? Email,
    string? Phone,
    string? TaxNumber,
    string? AddressLine,
    string? PostalCode,
    string? City,
    string? CountryCode,
    string? Language,
    Guid? OrganizationId,
    string? OrganizationName,
    string? Source,
    string? LegalBasisNote,
    MarketingStatus MarketingStatus,
    DateTime? MarketingStatusSetOnUtc,
    string? MarketingStatusSetBy,
    bool DoNotContact,
    DateTime? DoNotContactOnUtc,
    string? DoNotContactReason,
    string? UserId,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>What a product has switched on for its parties (<c>PartiesOptions</c>).</summary>
public sealed record PartiesSettingsDto(bool MarketingFieldsEnabled, bool AllowPersons, bool AllowOrganizations);
