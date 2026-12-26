namespace FieldOps.SharedKernel.Persistence;

/// <summary>
/// An entity that belongs to one tenant. Queries are filtered to the current tenant automatically,
/// and <see cref="TenantId"/> is assigned on insert and can never change.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}

/// <summary>An entity whose creation and last modification (time and user) are recorded automatically.</summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; }

    /// <summary>Null when created without a signed-in user, e.g. by self-registration.</summary>
    Guid? CreatedBy { get; }

    DateTimeOffset? ModifiedAt { get; }

    Guid? ModifiedBy { get; }
}

/// <summary>A DbContext that exposes the tenant its tenant query filters compare against.</summary>
public interface ITenantScopedDbContext
{
    Guid? CurrentTenantId { get; }
}

/// <summary>Thrown when a change would write data outside the current tenant.</summary>
public sealed class TenantIsolationException(string message) : InvalidOperationException(message);
