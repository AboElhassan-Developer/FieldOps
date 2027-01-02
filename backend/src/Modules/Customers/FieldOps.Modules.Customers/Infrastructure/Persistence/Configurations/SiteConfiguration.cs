using FieldOps.Modules.Customers.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FieldOps.Modules.Customers.Infrastructure.Persistence.Configurations;

internal sealed class SiteConfiguration : IEntityTypeConfiguration<Site>
{
    public void Configure(EntityTypeBuilder<Site> builder)
    {
        builder.ToTable("Sites");

        builder.HasKey(site => site.Id);
        builder.Property(site => site.Id).ValueGeneratedNever();

        builder.Property(site => site.Label).HasMaxLength(Site.LabelMaxLength).IsRequired();
        builder.Property(site => site.AddressLine).HasMaxLength(Site.AddressLineMaxLength).IsRequired();
        builder.Property(site => site.Area).HasMaxLength(Site.AreaMaxLength).IsRequired();
        builder.Property(site => site.City).HasMaxLength(Site.CityMaxLength).IsRequired();
        builder.Property(site => site.AccessNotes).HasMaxLength(Site.AccessNotesMaxLength);
        builder.Property(site => site.Version).IsRowVersion();

        // Lists a customer's sites. Needed explicitly: EF Core would otherwise treat the filtered index below as
        // covering the foreign key, but that index holds only default sites.
        builder.HasIndex(site => site.CustomerId);

        // At most one default site per customer, even when two users choose a default at the same moment.
        builder.HasIndex(site => new { site.CustomerId, site.IsDefault })
            .IsUnique()
            .HasFilter("[IsDefault] = 1")
            .HasDatabaseName("UX_Sites_CustomerId_Default");
    }
}
