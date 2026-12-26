using FieldOps.SharedKernel.Results;

namespace FieldOps.Modules.Identity.Application.Authentication;

internal static class LoginErrors
{
    /// <summary>Returned for an unknown email and a wrong password alike, so callers cannot tell which.</summary>
    public static readonly Error InvalidCredentials = Error.Unauthorized(
        "invalid_credentials",
        "Invalid email or password.");

    public static readonly Error AccountLocked = Error.Unauthorized(
        "account_locked",
        "The account is temporarily locked after too many failed sign-in attempts. Try again later.");

    public static readonly Error UserDeactivated = Error.Forbidden(
        "user_deactivated",
        "This account has been deactivated.");

    public static readonly Error TenantSuspended = Error.Forbidden(
        "tenant_suspended",
        "This company's account is suspended.");
}
