using Trislab.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Trislab.Modules.Identity.Data;

public sealed class ApiKeyConfig : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Not multitenant: a key is found by its prefix before a tenant is known. Every other query filters by
        // TenantId itself.
        builder.ToTable("ApiKeys", IdentityModuleConstants.SchemaName);
        builder.HasKey(k => k.Id);
        builder.Property(k => k.Id).ValueGeneratedNever();
        builder.Property(k => k.TenantId).IsRequired().HasMaxLength(64);
        builder.Property(k => k.ServiceAccountId).IsRequired().HasMaxLength(450);
        builder.Property(k => k.Name).IsRequired().HasMaxLength(100);
        builder.Property(k => k.Prefix).IsRequired().HasMaxLength(ApiKey.PrefixLength);
        builder.Property(k => k.SecretHash).IsRequired().HasMaxLength(64);
        builder.Property(k => k.CreatedBy).IsRequired().HasMaxLength(450);
        builder.Property(k => k.RevokedBy).HasMaxLength(450);

        builder.HasIndex(k => k.Prefix).IsUnique();
        builder.HasIndex(k => new { k.TenantId, k.ServiceAccountId });
    }
}
