using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Parties.Contracts;

namespace TestHost;

internal static class TestPartyProfileEndpoints
{
    /// <summary>
    /// PUT /party-profiles/{partyId} adds or renames the profile of a party of the caller's tenant (404 when the
    /// party is not found there); GET returns the profile with the party's name and its do-not-contact flag,
    /// read through <see cref="IPartyReader"/>. The group requires a signed-in user.
    /// </summary>
    public static RouteGroupBuilder MapTestPartyProfileEndpoints(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        group.MapPut("/party-profiles/{partyId:guid}", async Task<Results<NoContent, NotFound>> (Guid partyId, PartyProfileRequest request, TestDbContext db, IPartyReader parties, CancellationToken ct) =>
        {
            if (await parties.GetAsync(partyId, ct) is null)
            {
                return TypedResults.NotFound();
            }

            var profile = await db.PartyProfiles.FirstOrDefaultAsync(p => p.Id == partyId, ct);
            if (profile is null)
            {
                db.PartyProfiles.Add(TestPartyProfile.Create(partyId, request.Nickname));
            }
            else
            {
                profile.Rename(request.Nickname);
            }

            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        });

        group.MapGet("/party-profiles/{partyId:guid}", async Task<Results<Ok<PartyProfileResponse>, NotFound>> (Guid partyId, TestDbContext db, IPartyReader parties, CancellationToken ct) =>
        {
            var profile = await db.PartyProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == partyId, ct);
            var party = profile is null ? null : await parties.GetAsync(partyId, ct);
            if (party is null)
            {
                return TypedResults.NotFound();
            }

            var blocked = await parties.GetDoNotContactAsync([partyId], ct);
            return TypedResults.Ok(new PartyProfileResponse(profile!.PartyId, profile.Nickname, party.Name, blocked.Contains(partyId)));
        });

        return group;
    }

    internal sealed record PartyProfileRequest(string Nickname);

    internal sealed record PartyProfileResponse(Guid PartyId, string Nickname, string PartyName, bool DoNotContact);
}
