using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Contracts.Dtos;
using Trislab.Modules.Parties.Data;
using Trislab.Modules.Parties.Domain;

namespace Trislab.Modules.Parties.Services;

/// <summary>Shared reads of the module: mapping to the DTO and the duplicate check.</summary>
internal static class PartySupport
{
    public static async Task<Party> GetPartyAsync(this PartiesDbContext db, Guid partyId, CancellationToken ct)
        => await db.Parties.FirstOrDefaultAsync(p => p.Id == partyId, ct).ConfigureAwait(false)
           ?? throw PartyErrors.PartyNotFound(partyId);

    /// <summary>Checks that <paramref name="organizationId"/> is a legal person of the tenant.</summary>
    public static async Task EnsureOrganizationAsync(this PartiesDbContext db, Guid organizationId, CancellationToken ct)
    {
        var exists = await db.Parties.AsNoTracking()
            .AnyAsync(p => p.Id == organizationId && p.Kind == PartyKind.Organization, ct).ConfigureAwait(false);
        if (!exists)
        {
            throw PartyErrors.OrganizationNotFound(organizationId);
        }
    }

    /// <summary>The other parties with the same e-mail or tax number (case, spaces and dashes ignored).</summary>
    public static async Task<IReadOnlyList<Party>> FindDuplicatesAsync(
        this PartiesDbContext db, string? email, string? taxNumber, Guid? excludePartyId, CancellationToken ct)
    {
        var emailKey = Party.NormalizeEmail(email);
        var taxKey = Party.NormalizeTaxNumber(taxNumber);
        if (emailKey is null && taxKey is null)
        {
            return [];
        }

        return await db.Parties.AsNoTracking()
            .Where(p => (excludePartyId == null || p.Id != excludePartyId)
                && ((emailKey != null && p.EmailKey == emailKey) || (taxKey != null && p.TaxNumberKey == taxKey)))
            .OrderBy(p => p.Name)
            .Take(10)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public static async Task<IReadOnlyList<PartyDto>> ToDtosAsync(
        this PartiesDbContext db, IReadOnlyCollection<Party> parties, CancellationToken ct)
    {
        var orgIds = parties.Where(p => p.OrganizationId != null).Select(p => p.OrganizationId!.Value).Distinct().ToList();
        var names = orgIds.Count == 0
            ? []
            : await db.Parties.AsNoTracking().Where(p => orgIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Name, ct).ConfigureAwait(false);
        return parties.Select(p => p.ToDto(p.OrganizationId is { } o && names.TryGetValue(o, out var n) ? n : null)).ToList();
    }

    public static PartyDto ToDto(this Party p, string? organizationName) => new(
        p.Id, p.Kind, p.Name, p.Email, p.Phone, p.TaxNumber, p.AddressLine, p.PostalCode, p.City, p.CountryCode,
        p.Language, p.OrganizationId, organizationName, p.Source, p.LegalBasisNote, p.MarketingStatus,
        p.MarketingStatusSetOnUtc, p.MarketingStatusSetBy, p.DoNotContact, p.DoNotContactOnUtc,
        p.DoNotContactReason, p.UserId, p.CreatedAtUtc, p.UpdatedAtUtc);
}
