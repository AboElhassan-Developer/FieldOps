namespace FieldOps.Modules.Identity.Contracts;

/// <summary>Role names used for authorization across all modules.</summary>
public static class IdentityRoles
{
    /// <summary>Operates the platform; not bound to a tenant.</summary>
    public const string PlatformAdmin = "PlatformAdmin";

    /// <summary>Manages a tenant's users, settings and catalog.</summary>
    public const string TenantAdmin = "TenantAdmin";

    /// <summary>Creates work orders and schedules technicians.</summary>
    public const string Dispatcher = "Dispatcher";

    /// <summary>Works on assigned jobs.</summary>
    public const string Technician = "Technician";
}
