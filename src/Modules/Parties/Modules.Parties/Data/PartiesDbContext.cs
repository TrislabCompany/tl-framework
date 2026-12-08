using Finbuckle.MultiTenant.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Trislab.Framework.Persistence.Context;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Framework.Shared.Persistence;
using Trislab.Modules.Parties.Domain;

namespace Trislab.Modules.Parties.Data;

/// <summary>
/// The register of parties. A <see cref="BaseDbContext"/>: every row is stamped with the tenant and filtered by
/// it, in both tenancy modes, so a tenant never sees another tenant's parties.
/// </summary>
public sealed class PartiesDbContext : BaseDbContext
{
    public const string Schema = "parties";

    public PartiesDbContext(
        ITenantAccessor multiTenantContextAccessor,
        DbContextOptions<PartiesDbContext> options,
        IOptions<DatabaseOptions> settings,
        IHostEnvironment environment) : base(multiTenantContextAccessor, options, settings, environment) { }

    public DbSet<Party> Parties => Set<Party>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PartiesDbContext).Assembly);
        // base.OnModelCreating runs LAST so the tenant filter reaches every configured entity.
        base.OnModelCreating(modelBuilder);
    }
}
