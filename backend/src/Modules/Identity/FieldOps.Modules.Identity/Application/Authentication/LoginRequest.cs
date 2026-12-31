using FieldOps.Modules.Identity.Resources;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace FieldOps.Modules.Identity.Application.Authentication;

public sealed record LoginRequest(string Email, string Password);

/// <param name="AccessToken">JWT to send in the <c>Authorization: Bearer</c> header.</param>
/// <param name="TokenType">Always <c>Bearer</c>.</param>
/// <param name="ExpiresIn">Access token lifetime in seconds.</param>
/// <param name="MustChangePassword">
/// True while the user has a temporary password; only changing it and reading the profile are allowed until then.
/// </param>
public sealed record LoginResponse(string AccessToken, string TokenType, int ExpiresIn, bool MustChangePassword);

internal sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator(IStringLocalizer<IdentityMessages> localizer)
    {
        RuleFor(request => request.Email).NotEmpty().MaximumLength(256)
            .WithName(_ => localizer["Email"]);
        RuleFor(request => request.Password).NotEmpty().MaximumLength(128)
            .WithName(_ => localizer["Password"]);
    }
}
