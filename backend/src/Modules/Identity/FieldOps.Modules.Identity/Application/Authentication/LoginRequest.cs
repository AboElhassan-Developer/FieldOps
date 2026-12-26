using FluentValidation;

namespace FieldOps.Modules.Identity.Application.Authentication;

public sealed record LoginRequest(string Email, string Password);

/// <param name="AccessToken">JWT to send in the <c>Authorization: Bearer</c> header.</param>
/// <param name="TokenType">Always <c>Bearer</c>.</param>
/// <param name="ExpiresIn">Access token lifetime in seconds.</param>
public sealed record LoginResponse(string AccessToken, string TokenType, int ExpiresIn);

internal sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(request => request.Email).NotEmpty().MaximumLength(256);
        RuleFor(request => request.Password).NotEmpty().MaximumLength(128);
    }
}
