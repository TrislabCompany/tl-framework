using Mediator;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.Parties.Contracts.Dtos;

namespace Trislab.Modules.Parties.Contracts.v1.Parties;

/// <summary>
/// Creates a party. When another party has the same e-mail or tax number the command fails with 409 and the
/// existing parties' ids, unless <c>AllowDuplicate</c> is true (the user chose to add it anyway).
/// </summary>
public sealed record CreatePartyCommand(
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
    bool AllowDuplicate = false) : ICommand<Guid>;

/// <summary>Updates the register fields of a party; a party's kind never changes.</summary>
public sealed record UpdatePartyCommand(
    Guid PartyId,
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
    bool AllowDuplicate = false) : ICommand<Guid>;

/// <summary>Deletes a party (soft), detaches its people and sends <c>PartyDeleted</c>.</summary>
public sealed record DeletePartyCommand(Guid PartyId) : ICommand<Guid>;

/// <summary>Sets source, legal-basis note and marketing status; the date and the user are recorded. Needs the marketing fields switched on.</summary>
public sealed record SetPartyMarketingCommand(
    Guid PartyId,
    string? Source,
    string? LegalBasisNote,
    MarketingStatus MarketingStatus) : ICommand<Guid>;

/// <summary>Sets or clears do-not-contact; a reason and the date are recorded when it is set.</summary>
public sealed record SetPartyDoNotContactCommand(Guid PartyId, bool DoNotContact, string? Reason) : ICommand<Guid>;

/// <summary>Links a party to the user account of the same person, or unlinks it when <c>UserId</c> is null.</summary>
public sealed record SetPartyUserCommand(Guid PartyId, string? UserId) : ICommand<Guid>;

public sealed record GetPartyQuery(Guid PartyId) : IQuery<PartyDto>;

/// <summary>Search by part of a name, e-mail or the name of the legal person; filter by kind or by legal person.</summary>
public sealed record GetPartiesQuery(
    string? Search = null,
    PartyKind? Kind = null,
    Guid? OrganizationId = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<PagedResponse<PartyDto>>;

/// <summary>The parties that already have this e-mail or tax number, for the warning before a create or update.</summary>
public sealed record FindPartyDuplicatesQuery(
    string? Email,
    string? TaxNumber,
    Guid? ExcludePartyId = null) : IQuery<IReadOnlyList<PartyDto>>;

public sealed record GetPartiesSettingsQuery : IQuery<PartiesSettingsDto>;
