using FieldOps.Modules.Operations.Domain;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.Modules.Operations.Infrastructure.Persistence;

public sealed class OperationsModuleDbContext(
    DbContextOptions<OperationsModuleDbContext> options, ITenantContext tenantContext)
    : DbContext(options), ITenantScopedDbContext
{
    public const string Schema = "operations";

    public Guid? CurrentTenantId => tenantContext.TenantId;

    public DbSet<ServiceCategory> ServiceCategories => Set<ServiceCategory>();

    public DbSet<Service> Services => Set<Service>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OperationsModuleDbContext).Assembly);
        modelBuilder.ApplyTenantQueryFilters(this);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }
}
