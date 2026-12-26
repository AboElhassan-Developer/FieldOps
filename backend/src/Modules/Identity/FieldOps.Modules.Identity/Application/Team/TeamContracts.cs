using FieldOps.Modules.Identity.Contracts;

namespace FieldOps.Modules.Identity.Application.Team;

/// <summary>Roles a Tenant Admin can assign. Platform administration is never assignable by a tenant.</summary>
public enum TeamRole
{
    TenantAdmin,
    Dispatcher,
    Technician,
}

internal static class TeamRoles
{
    public static string ToRoleName(this TeamRole role) => role switch
    {
        TeamRole.TenantAdmin => IdentityRoles.TenantAdmin,
        TeamRole.Dispatcher => IdentityRoles.Dispatcher,
        TeamRole.Technician => IdentityRoles.Technician,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown team role."),
    };

    public static TeamRole FromRoleName(string roleName) => roleName switch
    {
        IdentityRoles.TenantAdmin => TeamRole.TenantAdmin,
        IdentityRoles.Dispatcher => TeamRole.Dispatcher,
        IdentityRoles.Technician => TeamRole.Technician,
        _ => throw new InvalidOperationException($"Role '{roleName}' is not a team role."),
    };
}

/// <param name="TemporaryPassword">Must meet the password policy; the member must change it on first sign-in.</param>
public sealed record CreateTeamMemberRequest(
    string FullName,
    string Email,
    string? PhoneNumber,
    TeamRole Role,
    string TemporaryPassword);

public sealed record UpdateTeamMemberRequest(string FullName, string? PhoneNumber);

public sealed record ChangeRoleRequest(TeamRole Role);

public sealed record ResetPasswordRequest(string TemporaryPassword);

public sealed record TeamMemberResponse(
    Guid Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    TeamRole Role,
    bool IsActive,
    bool MustChangePassword,
    DateTimeOffset CreatedAt);
