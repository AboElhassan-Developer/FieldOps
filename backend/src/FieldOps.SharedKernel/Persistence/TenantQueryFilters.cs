using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.SharedKernel.Persistence;

public static class TenantQueryFilters
{
    /// <summary>Name of the tenant query filter; disable it explicitly with <c>IgnoreQueryFilters([Name])</c>.</summary>
    public const string Name = "Tenant";

    /// <summary>
    /// Adds <c>entity.TenantId == context.CurrentTenantId</c> to every <see cref="ITenantOwned"/> entity.
    /// Without a current tenant the filter matches no rows, so a missing tenant hides data instead of exposing it.
    /// </summary>
    /// <remarks>Call at the end of <c>OnModelCreating</c>, after all entities are configured.</remarks>
    public static ModelBuilder ApplyTenantQueryFilters<TContext>(this ModelBuilder modelBuilder, TContext context)
        where TContext : DbContext, ITenantScopedDbContext
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentNullException.ThrowIfNull(context);

        var tenantOwnedTypes = modelBuilder.Model.GetEntityTypes()
            .Where(entityType => entityType.BaseType is null && typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType))
            .Select(entityType => entityType.ClrType)
            .ToList();

        foreach (var clrType in tenantOwnedTypes)
        {
            // EF Core recognises the context instance in the expression and reads CurrentTenantId per query.
            var entity = Expression.Parameter(clrType, "entity");
            var entityTenantId = Expression.Convert(
                Expression.Property(entity, nameof(ITenantOwned.TenantId)), typeof(Guid?));
            var currentTenantId = Expression.Property(
                Expression.Constant(context), nameof(ITenantScopedDbContext.CurrentTenantId));

            modelBuilder.Entity(clrType).HasQueryFilter(
                Name, Expression.Lambda(Expression.Equal(entityTenantId, currentTenantId), entity));
        }

        return modelBuilder;
    }
}
