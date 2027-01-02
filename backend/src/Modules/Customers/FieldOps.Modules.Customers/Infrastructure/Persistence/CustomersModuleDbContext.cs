using FieldOps.Modules.Customers.Domain;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.Modules.Customers.Infrastructure.Persistence;

public sealed class CustomersModuleDbContext(
    DbContextOptions<CustomersModuleDbContext> options, ITenantContext tenantContext)
    : DbContext(options), ITenantScopedDbContext
{
    public const string Schema = "customers";

    public Guid? CurrentTenantId => tenantContext.TenantId;

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Site> Sites => Set<Site>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CustomersModuleDbContext).Assembly);
        modelBuilder.ApplyTenantQueryFilters(this);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }
}
