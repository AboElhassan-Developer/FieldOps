using FieldOps.Modules.Identity.Domain;
using FluentValidation;

namespace FieldOps.Modules.Identity.Application.Team;

internal static class TeamRules
{
    private const int EmailMaxLength = 256;
    private const int PasswordMaxLength = 128;

    public static void FullName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(User.FullNameMaxLength);

    public static void PhoneNumber<T>(this IRuleBuilder<T, string?> rule) =>
        rule.MaximumLength(User.PhoneNumberMaxLength)
            .Matches(@"^\+?[0-9 \-]*$").WithMessage("Phone number may contain digits, spaces, '-' and a leading '+'.");

    public static void Email<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(EmailMaxLength).EmailAddress();

    // Strength is checked by the Identity password policy, the single source of those rules.
    public static void TemporaryPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(PasswordMaxLength);
}

internal sealed class CreateTeamMemberRequestValidator : AbstractValidator<CreateTeamMemberRequest>
{
    public CreateTeamMemberRequestValidator()
    {
        RuleFor(request => request.FullName).FullName();
        RuleFor(request => request.Email).Email();
        RuleFor(request => request.PhoneNumber).PhoneNumber();
        RuleFor(request => request.Role).IsInEnum();
        RuleFor(request => request.TemporaryPassword).TemporaryPassword();
    }
}

internal sealed class UpdateTeamMemberRequestValidator : AbstractValidator<UpdateTeamMemberRequest>
{
    public UpdateTeamMemberRequestValidator()
    {
        RuleFor(request => request.FullName).FullName();
        RuleFor(request => request.PhoneNumber).PhoneNumber();
    }
}

internal sealed class ChangeRoleRequestValidator : AbstractValidator<ChangeRoleRequest>
{
    public ChangeRoleRequestValidator() => RuleFor(request => request.Role).IsInEnum();
}

internal sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator() => RuleFor(request => request.TemporaryPassword).TemporaryPassword();
}
