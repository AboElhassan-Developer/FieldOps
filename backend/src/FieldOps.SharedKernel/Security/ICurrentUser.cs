namespace FieldOps.SharedKernel.Security;

/// <summary>The authenticated user of the current request.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>The user id. Throws when the request is not authenticated.</summary>
    Guid UserId { get; }

    /// <summary>The user's tenant; null for platform administrators and anonymous requests.</summary>
    Guid? TenantId { get; }

    IReadOnlyCollection<string> Roles { get; }

    /// <summary>The sign-in session of the access token; null if the token carries none.</summary>
    Guid? SessionId { get; }

    bool IsInRole(string role);
}
