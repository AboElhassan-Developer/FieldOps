using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.ArchitectureTests;

/// <summary>Every table with a TenantId must be filtered by tenant, unless explicitly exempted with a reason.</summary>
public sealed class TenantIsolationConventionTests
{
    /// <summary>
    /// Entities with a TenantId that are intentionally not filtered automatically.
    /// <see cref="User"/>: sign-in must find a user by email before the tenant is known;
    /// queries listing a tenant's users filter by tenant explicitly and are covered by isolation tests.
    /// </summary>
    private static readonly HashSet<Type> Exemptions = [typeof(User)];

    [Fact]
    public void EveryEntityWithATenantId_HasTheTenantQueryFilter()
    {
        var violations = new List<string>();

        foreach (var dbContext in CreateModuleDbContexts())
        {
            using (dbContext)
            {
                var unfiltered = dbContext.Model.GetEntityTypes()
                    .Where(entityType => entityType.FindProperty(nameof(ITenantOwned.TenantId)) is not null)
                    .Where(entityType => !Exemptions.Contains(entityType.ClrType))
                    .Where(entityType => entityType.FindDeclaredQueryFilter(TenantQueryFilters.Name) is null)
                    .Select(entityType => $"{dbContext.GetType().Name}: {entityType.DisplayName()}");

                violations.AddRange(unfiltered);
            }
        }

        Assert.True(
            violations.Count == 0,
            "Entities with a TenantId must implement ITenantOwned and call ApplyTenantQueryFilters: "
            + string.Join(", ", violations));
    }

    // Add each module's DbContext here when it is created.
    private static IEnumerable<DbContext> CreateModuleDbContexts()
    {
        yield return new IdentityModuleDbContext(
            new DbContextOptionsBuilder<IdentityModuleDbContext>().UseSqlServer("Server=unused").Options);
    }
}
