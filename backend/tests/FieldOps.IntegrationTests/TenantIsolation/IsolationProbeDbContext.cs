using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.IntegrationTests.TenantIsolation;

/// <summary>Test-only tenant-owned, audited entity, configured exactly like a module's business entity.</summary>
public sealed class IsolationProbe : ITenantOwned, IAuditable
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public Guid? ModifiedBy { get; private set; }
}

/// <summary>Test-only module DbContext using the shared tenant isolation building blocks.</summary>
public sealed class IsolationProbeDbContext(DbContextOptions<IsolationProbeDbContext> options, ITenantContext tenantContext)
    : DbContext(options), ITenantScopedDbContext
{
    public Guid? CurrentTenantId => tenantContext.TenantId;

    public DbSet<IsolationProbe> Probes => Set<IsolationProbe>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("isolation");
        modelBuilder.Entity<IsolationProbe>(entity =>
        {
            entity.Property(probe => probe.Id).ValueGeneratedNever();
            entity.Property(probe => probe.Name).HasMaxLength(100);
            entity.HasIndex(probe => probe.TenantId);
        });

        modelBuilder.ApplyTenantQueryFilters(this);
    }
}
