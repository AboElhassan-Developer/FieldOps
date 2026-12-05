using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FieldOps.Modules.Identity.Infrastructure.Persistence.Configurations;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.Property(r => r.Id).ValueGeneratedNever();

        // Roles are fixed reference data, created by migration with stable ids and concurrency stamps.
        builder.HasData(
            SeedRole("0193b5a0-0000-7000-8000-000000000001", IdentityRoles.PlatformAdmin),
            SeedRole("0193b5a0-0000-7000-8000-000000000002", IdentityRoles.TenantAdmin),
            SeedRole("0193b5a0-0000-7000-8000-000000000003", IdentityRoles.Dispatcher),
            SeedRole("0193b5a0-0000-7000-8000-000000000004", IdentityRoles.Technician));
    }

    private static Role SeedRole(string id, string name) => new()
    {
        Id = Guid.Parse(id),
        Name = name,
        NormalizedName = name.ToUpperInvariant(),
        ConcurrencyStamp = id,
    };
}
