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

    /// <summary>Sign-in session the token belongs to (OpenID Connect "sid").</summary>
    public const string SessionId = "sid";

    /// <summary>Present with value <c>true</c> while the user must replace a temporary password.</summary>
    public const string MustChangePassword = "must_change_password";
}
