using Microsoft.AspNetCore.Authorization;

namespace FieldOps.SharedKernel.Security;

/// <summary>
/// Fails while the access token says the user must replace a temporary password.
/// Part of the default and fallback policies, so every endpoint requires it unless it opts out.
/// </summary>
public sealed class PasswordChangedRequirement : AuthorizationHandler<PasswordChangedRequirement>, IAuthorizationRequirement
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PasswordChangedRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!context.User.HasClaim(FieldOpsClaimTypes.MustChangePassword, "true"))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

public static class AuthorizationPolicies
{
    /// <summary>
    /// Any signed-in user, including one who must still change a temporary password.
    /// Only for the endpoints needed to change it (change password, current user profile).
    /// </summary>
    public const string AllowPendingPasswordChange = "allow-pending-password-change";
}
