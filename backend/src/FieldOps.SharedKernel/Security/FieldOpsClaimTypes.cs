namespace FieldOps.SharedKernel.Security;

/// <summary>Claim names used in access tokens. Short JWT-style names keep tokens small and readable.</summary>
public static class FieldOpsClaimTypes
{
    /// <summary>User id (JWT "sub").</summary>
    public const string UserId = "sub";

    /// <summary>Owning tenant id; absent for platform administrators.</summary>
    public const string TenantId = "tenant_id";

    public const string Role = "role";

    public const string Email = "email";

    /// <summary>Unique token id (JWT "jti").</summary>
    public const string TokenId = "jti";
}
