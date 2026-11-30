using Trislab.Modules.Translations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Trislab.Modules.Translations.Data.Configurations;

internal sealed class TranslationOverrideConfiguration : IEntityTypeConfiguration<TranslationOverride>
{
    public void Configure(EntityTypeBuilder<TranslationOverride> builder)
    {
        builder.ToTable("Overrides");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Culture).HasMaxLength(TranslationOverride.CultureMaxLength).IsRequired();
        builder.Property(x => x.Namespace).HasMaxLength(TranslationOverride.NamespaceMaxLength).IsRequired();
        builder.Property(x => x.Key).HasMaxLength(TranslationOverride.KeyMaxLength).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(TranslationOverride.ValueMaxLength).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        // One override per key: a second set replaces the first.
        builder.HasIndex(x => new { x.Culture, x.Namespace, x.Key })
            .IsUnique()
            .HasDatabaseName("UX_Overrides_Culture_Namespace_Key");

        builder.Ignore(x => x.DomainEvents);
    }
}
