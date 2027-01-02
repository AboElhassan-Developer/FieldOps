using FieldOps.Modules.Operations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FieldOps.Modules.Operations.Infrastructure.Persistence.Configurations;

internal sealed class ServiceCategoryConfiguration : IEntityTypeConfiguration<ServiceCategory>
{
    public void Configure(EntityTypeBuilder<ServiceCategory> builder)
    {
        builder.ToTable("ServiceCategories");

        builder.HasKey(category => category.Id);
        builder.Property(category => category.Id).ValueGeneratedNever();

        builder.Property(category => category.Name).HasMaxLength(ServiceCategory.NameMaxLength).IsRequired();
        builder.Property(category => category.SearchName).HasMaxLength(ServiceCategory.NameMaxLength).IsRequired();
        builder.Property(category => category.Version).IsRowVersion();

        // One name per tenant, compared after normalization and including inactive categories (reactivate one
        // instead of adding it again). Also serves name search.
        builder.HasIndex(category => new { category.TenantId, category.SearchName })
            .IsUnique()
            .HasDatabaseName("UX_ServiceCategories_TenantId_SearchName");
        builder.HasIndex(category => new { category.TenantId, category.Name });
    }
}
