using FieldOps.Modules.Operations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FieldOps.Modules.Operations.Infrastructure.Persistence.Configurations;

internal sealed class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.ToTable("Services", table =>
        {
            table.HasCheckConstraint("CK_Services_DefaultPrice", "[DefaultPrice] >= 0");
            table.HasCheckConstraint(
                "CK_Services_EstimatedDurationMinutes",
                $"[EstimatedDurationMinutes] BETWEEN {Service.MinDurationMinutes} AND {Service.MaxDurationMinutes}");
        });

        builder.HasKey(service => service.Id);
        builder.Property(service => service.Id).ValueGeneratedNever();

        builder.Property(service => service.Name).HasMaxLength(Service.NameMaxLength).IsRequired();
        builder.Property(service => service.SearchName).HasMaxLength(Service.NameMaxLength).IsRequired();
        builder.Property(service => service.DefaultPrice).HasPrecision(Service.PricePrecision, Service.PriceScale);
        builder.Property(service => service.Version).IsRowVersion();

        // Categories and services are never deleted, so a delete must never cascade.
        builder.HasOne<ServiceCategory>()
            .WithMany()
            .HasForeignKey(service => service.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        // One name per category, compared after normalization and including inactive services. The same name
        // may appear in different categories (e.g. "Installation").
        builder.HasIndex(service => new { service.CategoryId, service.SearchName })
            .IsUnique()
            .HasDatabaseName("UX_Services_CategoryId_SearchName");
        builder.HasIndex(service => new { service.TenantId, service.Name });
        builder.HasIndex(service => new { service.TenantId, service.SearchName });
    }
}
