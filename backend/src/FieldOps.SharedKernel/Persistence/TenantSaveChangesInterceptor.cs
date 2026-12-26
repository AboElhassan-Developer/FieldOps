using FieldOps.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FieldOps.SharedKernel.Persistence;

/// <summary>
/// Assigns the current tenant to new <see cref="ITenantOwned"/> entities and rejects any change that would
/// move data to, or write data of, another tenant. Second line of defence after the tenant query filter.
/// </summary>
public sealed class TenantSaveChangesInterceptor(ITenantContext tenantContext) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<ITenantOwned>())
        {
            var tenantId = entry.Property(entity => entity.TenantId);

            switch (entry.State)
            {
                case EntityState.Added:
                    var currentTenant = tenantContext.TenantId
                        ?? throw new TenantIsolationException(
                            $"Cannot add {entry.Metadata.DisplayName()} without a current tenant.");

                    if (tenantId.CurrentValue == Guid.Empty)
                    {
                        tenantId.CurrentValue = currentTenant;
                    }
                    else if (tenantId.CurrentValue != currentTenant)
                    {
                        throw new TenantIsolationException(
                            $"Cannot add {entry.Metadata.DisplayName()} for another tenant.");
                    }

                    break;

                case EntityState.Modified or EntityState.Deleted:
                    if (tenantId.IsModified && tenantId.CurrentValue != tenantId.OriginalValue)
                    {
                        throw new TenantIsolationException(
                            $"The tenant of {entry.Metadata.DisplayName()} cannot be changed.");
                    }

                    if (tenantId.OriginalValue != tenantContext.TenantId)
                    {
                        throw new TenantIsolationException(
                            $"Cannot change {entry.Metadata.DisplayName()} of another tenant.");
                    }

                    break;
            }
        }
    }
}
