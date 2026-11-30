using Trislab.Framework.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Trislab.Modules.Translations.Data;

public sealed class TranslationsDbInitializer(
    TranslationsDbContext dbContext,
    ILogger<TranslationsDbInitializer> logger) : IDbInitializer
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        if ((await dbContext.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).Any())
        {
            await dbContext.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            logger.LogInformation("[Translations] applied migrations");
        }
    }

    // A product starts with no overrides: every text comes from its catalog files.
    public Task SeedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
