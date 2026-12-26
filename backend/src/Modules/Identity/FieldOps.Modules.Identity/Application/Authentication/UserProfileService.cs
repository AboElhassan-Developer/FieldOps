using FieldOps.Modules.Identity.Domain;
using FieldOps.SharedKernel.Results;
using Microsoft.AspNetCore.Identity;

namespace FieldOps.Modules.Identity.Application.Authentication;

public sealed record UserProfileResponse(
    Guid UserId,
    string Email,
    string FullName,
    Guid? TenantId,
    string PreferredLanguage,
    IReadOnlyList<string> Roles);

/// <summary>Returns the signed-in user's profile.</summary>
public sealed class UserProfileService(UserManager<User> userManager)
{
    private static readonly Error UserNotFound = Error.Unauthorized(
        "user_not_found",
        "The signed-in user no longer exists.");

    public async Task<Result<UserProfileResponse>> GetAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return UserNotFound;
        }

        var roles = await userManager.GetRolesAsync(user);

        return new UserProfileResponse(
            user.Id,
            user.Email ?? string.Empty,
            user.FullName,
            user.TenantId,
            user.PreferredLanguage,
            [.. roles]);
    }
}
