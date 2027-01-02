namespace FieldOps.Modules.Identity.Contracts;

/// <summary>
/// Authorization policies by role. Endpoints use these policies instead of <c>[Authorize(Roles = ...)]</c>,
/// because a roles-only attribute skips the default policy (including the temporary password check).
/// </summary>
public static class IdentityPolicies
{
    /// <summary>Signed-in Tenant Admin who has replaced any temporary password.</summary>
    public const string TenantAdmin = "tenant-admin";

    /// <summary>
    /// Signed-in Tenant Admin or Dispatcher who has replaced any temporary password: the office staff who manage
    /// customers, work orders and invoices.
    /// </summary>
    public const string TenantAdminOrDispatcher = "tenant-admin-or-dispatcher";
}
