using Trislab.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Trislab.Modules.Identity.Data;

public class ImpersonationHandoffConfig : IEntityTypeConfiguration<ImpersonationHandoff>
{
    public void Configure(EntityTypeBuilder<ImpersonationHandoff> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // NOT multitenant, like the grant it belongs to: the app that redeems it has no tenant yet.
        builder.ToTable("ImpersonationHandoffs", IdentityModuleConstants.SchemaName);
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever().HasMaxLength(64);
        builder.Property(h => h.GrantJti).IsRequired().HasMaxLength(64);
        builder.Property(h => h.App).IsRequired().HasMaxLength(16);
        builder.HasIndex(h => h.ExpiresAtUtc);
    }
}
