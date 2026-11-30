using Trislab.Framework.Persistence.Context;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.Translations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Trislab.Modules.Translations.Data;

public sealed class TranslationsDbContext : BaseDbContext
{
    public const string Schema = "translations";

    public TranslationsDbContext(
        ITenantAccessor tenants,
        DbContextOptions<TranslationsDbContext> options,
        IOptions<DatabaseOptions> settings,
        IHostEnvironment environment) : base(tenants, options, settings, environment) { }

    public DbSet<TranslationOverride> Overrides => Set<TranslationOverride>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TranslationsDbContext).Assembly);
        // base.OnModelCreating runs LAST so BaseDbContext's auto-apply sees fully-configured entities.
        base.OnModelCreating(modelBuilder);
    }
}
