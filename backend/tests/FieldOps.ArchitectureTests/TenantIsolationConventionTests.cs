using System.Reflection;
using FieldOps.Modules.Customers.Infrastructure.Persistence;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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

    // Every DbContext in a module assembly is checked, so a new module cannot be forgotten.
    private static IEnumerable<DbContext> CreateModuleDbContexts()
    {
        Assembly[] moduleAssemblies =
        [
            Modules.Identity.AssemblyReference.Assembly,
            Modules.Customers.AssemblyReference.Assembly,
            Modules.Operations.AssemblyReference.Assembly,
            Modules.Billing.AssemblyReference.Assembly,
        ];

        var dbContextTypes = moduleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsSubclassOf(typeof(DbContext)))
            .ToList();
        Assert.Contains(typeof(IdentityModuleDbContext), dbContextTypes);
        Assert.Contains(typeof(CustomersModuleDbContext), dbContextTypes);

        // Building the model needs no database; constructor dependencies such as the tenant context are stubs.
        using var services = new ServiceCollection()
            .AddSingleton<ITenantContext>(new NoTenant())
            .BuildServiceProvider();

        foreach (var type in dbContextTypes)
        {
            var options = (DbContextOptionsBuilder)Activator.CreateInstance(
                typeof(DbContextOptionsBuilder<>).MakeGenericType(type))!;
            options.UseSqlServer("Server=unused");
            yield return (DbContext)ActivatorUtilities.CreateInstance(services, type, options.Options);
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
    }
}
