using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Trislab.Modules.Parties.Domain;

namespace Trislab.Modules.Parties.Data.Configurations;

public sealed class PartyConfiguration : IEntityTypeConfiguration<Party>
{
    public void Configure(EntityTypeBuilder<Party> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("Parties");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.EmailKey).HasMaxLength(254);
        builder.Property(x => x.Phone).HasMaxLength(40);
        builder.Property(x => x.TaxNumber).HasMaxLength(32);
        builder.Property(x => x.TaxNumberKey).HasMaxLength(32);
        builder.Property(x => x.AddressLine).HasMaxLength(200);
        builder.Property(x => x.PostalCode).HasMaxLength(20);
        builder.Property(x => x.City).HasMaxLength(100);
        builder.Property(x => x.CountryCode).HasMaxLength(2);
        builder.Property(x => x.Language).HasMaxLength(10);
        builder.Property(x => x.Source).HasMaxLength(200);
        builder.Property(x => x.LegalBasisNote).HasMaxLength(1000);
        builder.Property(x => x.MarketingStatus).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.MarketingStatusSetBy).HasMaxLength(64);
        builder.Property(x => x.DoNotContactReason).HasMaxLength(500);
        builder.Property(x => x.UserId).HasMaxLength(64);
        builder.Property(x => x.DeletedBy).HasMaxLength(64);

        // A person belongs to at most one legal person. No foreign key: a deleted (soft) legal person stays a row.
        builder.HasIndex(x => x.Name);
        builder.HasIndex(x => x.EmailKey);
        builder.HasIndex(x => x.TaxNumberKey);
        builder.HasIndex(x => x.OrganizationId);
        // One user is linked to at most one live party; Finbuckle adds the tenant to the unique index.
        builder.HasIndex(x => x.UserId).IsUnique().HasFilter("\"UserId\" IS NOT NULL AND \"IsDeleted\" = false");
        builder.Ignore(x => x.DomainEvents);
    }
}
