using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Parties.Contracts;
using Trislab.Modules.Parties.Domain;

namespace Trislab.Modules.Parties.Data;

/// <summary>
/// Demo parties for a starter's demo tenant: two legal persons and three natural persons, one of them in a
/// legal person. Made-up names and addresses only.
/// </summary>
public static class PartiesDemoData
{
    /// <summary>
    /// Adds the demo parties to the tenant of <paramref name="dbContext"/> when it has no party yet. Safe to
    /// run again; returns the number of parties added.
    /// </summary>
    public static async Task<int> SeedAsync(PartiesDbContext dbContext, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        if (await dbContext.Parties.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return 0;
        }

        var parties = CreateParties();

        dbContext.Parties.AddRange(parties);
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return parties.Count;
    }

    /// <summary>The demo parties. A tax number passes the check of its country (the Slovenian one is a modulus 11 check digit), so a host with that country's rule pack can use them.</summary>
    internal static List<Party> CreateParties()
    {
        var acme = Party.Create(PartyKind.Organization, "Example Builders Ltd", "office@example-builders.test", "+386 1 000 0001",
            "SI12345679", "Sample Street 1", "1000", "Ljubljana", "SI", "sl-SI", null);
        var north = Party.Create(PartyKind.Organization, "Northwind Demo Inc", "hello@northwind-demo.test", "+49 30 000 0002",
            "DE123456789", "Demo Allee 5", "10115", "Berlin", "DE", "en-US", null);
        var ana = Party.Create(PartyKind.Person, "Ana Example", "ana@example-builders.test", "+386 40 000 003",
            null, "Sample Street 1", "1000", "Ljubljana", "SI", "sl-SI", acme.Id);
        var marko = Party.Create(PartyKind.Person, "Marko Sample", "marko@sample.test", "+386 41 000 004",
            null, "Test Road 7", "2000", "Maribor", "SI", "sl-SI", null);
        var jane = Party.Create(PartyKind.Person, "Jane Demo", "jane@sample.test", null,
            null, "High Street 3", "SW1A 1AA", "London", "GB", "en-US", null);

        return [acme, north, ana, marko, jane];
    }
}
