using FieldOps.Modules.Identity.Resources;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace FieldOps.Modules.Identity.Application;

/// <summary>
/// Password policy and user name errors in the request language. Codes stay those of
/// <see cref="IdentityErrorDescriber"/>, which <see cref="IdentityResultErrors"/> maps to fields.
/// </summary>
internal sealed class LocalizedIdentityErrorDescriber(IStringLocalizer<IdentityMessages> localizer)
    : IdentityErrorDescriber
{
    public override IdentityError PasswordTooShort(int length) =>
        Error(nameof(PasswordTooShort), localizer["Passwords must be at least {0} characters.", length]);

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        Error(nameof(PasswordRequiresUniqueChars), localizer["Passwords must use at least {0} different characters.", uniqueChars]);

    public override IdentityError PasswordRequiresDigit() =>
        Error(nameof(PasswordRequiresDigit), localizer["Passwords must have at least one digit ('0'-'9')."]);

    public override IdentityError PasswordRequiresLower() =>
        Error(nameof(PasswordRequiresLower), localizer["Passwords must have at least one lowercase letter ('a'-'z')."]);

    public override IdentityError PasswordRequiresUpper() =>
        Error(nameof(PasswordRequiresUpper), localizer["Passwords must have at least one uppercase letter ('A'-'Z')."]);

    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        Error(nameof(PasswordRequiresNonAlphanumeric), localizer["Passwords must have at least one character that is not a letter or digit."]);

    // The user name is the email address; neither message repeats the value the user typed.
    public override IdentityError InvalidEmail(string? email) =>
        Error(nameof(InvalidEmail), localizer["The email address is invalid."]);

    public override IdentityError InvalidUserName(string? userName) =>
        Error(nameof(InvalidUserName), localizer["The email address contains characters that are not allowed."]);

    private static IdentityError Error(string code, string description) => new() { Code = code, Description = description };
}
