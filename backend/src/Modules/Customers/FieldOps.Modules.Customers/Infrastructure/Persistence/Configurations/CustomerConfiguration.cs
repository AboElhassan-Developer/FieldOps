using FieldOps.Modules.Customers.Domain;
using FieldOps.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FieldOps.Modules.Customers.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");

        builder.HasKey(customer => customer.Id);
        builder.Property(customer => customer.Id).ValueGeneratedNever();

        builder.Property(customer => customer.Name).HasMaxLength(Customer.NameMaxLength).IsRequired();
        builder.Property(customer => customer.SearchName).HasMaxLength(Customer.NameMaxLength).IsRequired();
        builder.Property(customer => customer.PrimaryPhone).HasMaxLength(PhoneNumbers.MaxLength).IsUnicode(false).IsRequired();
        builder.Property(customer => customer.SecondaryPhone).HasMaxLength(PhoneNumbers.MaxLength).IsUnicode(false);
        builder.Property(customer => customer.Email).HasMaxLength(Customer.EmailMaxLength);
        builder.Property(customer => customer.Version).IsRowVersion();

        // Default list order and name search within a tenant. Phone numbers are matched anywhere in the
        // number (with or without a country code), which an index cannot seek; a tenant's customers are scanned.
        // Customers and sites are never deleted, so a delete must never cascade.
        builder.HasMany(customer => customer.Sites)
            .WithOne()
            .HasForeignKey(site => site.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(customer => customer.Sites).HasField("_sites");

        builder.HasIndex(customer => new { customer.TenantId, customer.Name });
        builder.HasIndex(customer => new { customer.TenantId, customer.SearchName });
    }
}
