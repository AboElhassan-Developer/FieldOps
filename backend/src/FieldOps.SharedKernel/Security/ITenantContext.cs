namespace FieldOps.SharedKernel.Security;

/// <summary>
/// The tenant the current unit of work runs for. Tenant isolation depends on this abstraction,
/// not on the signed-in user, so work without a user (e.g. background jobs) can run for a tenant too.
/// </summary>
public interface ITenantContext
{
    /// <summary>The current tenant; null when there is none (anonymous requests, platform administrators).</summary>
    Guid? TenantId { get; }
}

/// <summary>Takes the tenant from the signed-in user of the current request.</summary>
public sealed class CurrentUserTenantContext(ICurrentUser currentUser) : ITenantContext
{
    public Guid? TenantId => currentUser.TenantId;
}
