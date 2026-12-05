using FieldOps.SharedKernel.Results;

namespace FieldOps.Modules.Identity.Application.Registration;

internal static class RegistrationErrors
{
    public static readonly Error EmailAlreadyRegistered = Error.Conflict(
        "email_already_registered",
        "An account with this email address already exists.");
}
