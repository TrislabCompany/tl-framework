using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Trislab.Framework.Persistence;

namespace Trislab.Modules.Parties.Data;

public sealed class PartiesDbInitializer(
    PartiesDbContext dbContext,
    ILogger<PartiesDbInitializer> logger) : IDbInitializer
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        if ((await dbContext.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).Any())
        {
            await dbContext.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            logger.LogInformation("[Parties] applied migrations");
        }
    }

    /// <summary>
    /// Nothing is seeded: a tenant starts with an empty register. A starter that wants demo parties calls
    /// <see cref="PartiesDemoData.SeedAsync"/> for its demo tenant.
    /// </summary>
    public Task SeedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
