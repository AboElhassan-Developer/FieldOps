using FieldOps.Modules.Identity.Application.Registration;
using FieldOps.SharedKernel.Results;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Identity;

namespace FieldOps.Modules.Identity.Application;

/// <summary>Maps ASP.NET Core Identity results to business errors.</summary>
internal static class IdentityResultErrors
{
    public static readonly Error ConcurrencyConflict = Error.Conflict(
        "concurrency_conflict",
        "The user was changed by someone else. Reload and try again.");

    /// <summary>
    /// Duplicate email or user name becomes a conflict; password policy errors belong to
    /// <paramref name="passwordField"/>; other errors (e.g. an invalid user name) to the email field.
    /// </summary>
    public static Error ToError(IdentityResult result, string passwordField)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Errors.Any(error => error.Code is
                nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return RegistrationErrors.EmailAlreadyRegistered;
        }

        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            return ConcurrencyConflict;
        }

        var fieldErrors = result.Errors
            .GroupBy(error => error.Code.StartsWith("Password", StringComparison.Ordinal) ? passwordField : "email")
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());

        return Error.Validation(ErrorCodes.ValidationFailed, "One or more validation errors occurred.", fieldErrors);
    }
}
