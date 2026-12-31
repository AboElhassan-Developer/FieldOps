using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Resources;
using FieldOps.SharedKernel.Globalization;
using FieldOps.SharedKernel.Results;
using FieldOps.SharedKernel.Security;
using FieldOps.SharedKernel.Web;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace FieldOps.Modules.Identity.Application.Account;

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record ChangeLanguageRequest(string Language);

internal sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator(IStringLocalizer<IdentityMessages> localizer)
    {
        RuleFor(request => request.CurrentPassword).NotEmpty().MaximumLength(128)
            .WithName(_ => localizer["Current password"]);
        RuleFor(request => request.NewPassword)
            .NotEmpty()
            .MaximumLength(128)
            .NotEqual(request => request.CurrentPassword).WithMessage("Choose a password different from the current one.")
            .WithName(_ => localizer["New password"]);
    }
}

internal sealed class ChangeLanguageRequestValidator : AbstractValidator<ChangeLanguageRequest>
{
    public ChangeLanguageRequestValidator(IStringLocalizer<IdentityMessages> localizer) =>
        RuleFor(request => request.Language)
            .NotEmpty()
            .Must(SupportedLanguages.IsSupported)
            .WithMessage($"Language must be one of: {string.Join(", ", SupportedLanguages.All)}.")
            .WithName(_ => localizer["Language"]);
}

/// <summary>Self-service account changes of the signed-in user (US-05, US-06).</summary>
public sealed class AccountService(UserManager<User> userManager, SessionService sessions, ICurrentUser currentUser)
{
    private static readonly Error UserNotFound = Error.Unauthorized(
        "user_not_found",
        "The signed-in user no longer exists.");

    private static readonly Error WrongCurrentPassword = Error.Validation(
        ErrorCodes.ValidationFailed,
        "One or more validation errors occurred.",
        new Dictionary<string, string[]> { ["currentPassword"] = ["The current password is incorrect."] });

    /// <summary>
    /// Changes the password, ends the user's other sessions and returns a new access token for the current session.
    /// Wrong current passwords count towards the sign-in lockout, so the endpoint cannot be used to guess passwords.
    /// </summary>
    public async Task<Result<LoginResponse>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await userManager.FindByIdAsync(currentUser.UserId.ToString());
        if (user is null)
        {
            return UserNotFound;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return LoginErrors.AccountLocked;
        }

        if (!await userManager.CheckPasswordAsync(user, request.CurrentPassword))
        {
            await userManager.AccessFailedAsync(user);
            return WrongCurrentPassword;
        }

        var changed = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!changed.Succeeded)
        {
            return IdentityResultErrors.ToError(changed, passwordField: "newPassword");
        }

        user.PasswordChanged();
        var updated = await userManager.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            return IdentityResultErrors.ToError(updated, passwordField: "newPassword");
        }

        if (await userManager.GetAccessFailedCountAsync(user) > 0)
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }

        await sessions.EndAllForUserExceptAsync(user.Id, currentUser.SessionId, cancellationToken);
        return await sessions.IssueAccessTokenAsync(user, currentUser.SessionId);
    }

    public async Task<Result> ChangeLanguageAsync(ChangeLanguageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await userManager.FindByIdAsync(currentUser.UserId.ToString());
        if (user is null)
        {
            return UserNotFound;
        }

        user.ChangePreferredLanguage(request.Language);
        var updated = await userManager.UpdateAsync(user);
        return updated.Succeeded ? Result.Success() : IdentityResultErrors.ToError(updated, passwordField: "newPassword");
    }
}
