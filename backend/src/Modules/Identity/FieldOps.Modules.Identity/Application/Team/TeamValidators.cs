using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Resources;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace FieldOps.Modules.Identity.Application.Team;

internal static class TeamRules
{
    private const int EmailMaxLength = 256;
    private const int PasswordMaxLength = 128;

    public static void FullName<T>(this IRuleBuilder<T, string> rule, IStringLocalizer localizer) =>
        rule.NotEmpty().MaximumLength(User.FullNameMaxLength)
            .WithName(_ => localizer["Full name"]);

    public static void PhoneNumber<T>(this IRuleBuilder<T, string?> rule, IStringLocalizer localizer) =>
        rule.MaximumLength(User.PhoneNumberMaxLength)
            .Matches(@"^\+?[0-9 \-]*$").WithMessage("Phone number may contain digits, spaces, '-' and a leading '+'.")
            .WithName(_ => localizer["Phone number"]);

    public static void Email<T>(this IRuleBuilder<T, string> rule, IStringLocalizer localizer) =>
        rule.NotEmpty().MaximumLength(EmailMaxLength).EmailAddress()
            .WithName(_ => localizer["Email"]);

    public static void Role<T>(this IRuleBuilder<T, TeamRole> rule, IStringLocalizer localizer) =>
        rule.IsInEnum()
            .WithName(_ => localizer["Role"]);

    // Strength is checked by the Identity password policy, the single source of those rules.
    public static void TemporaryPassword<T>(this IRuleBuilder<T, string> rule, IStringLocalizer localizer) =>
        rule.NotEmpty().MaximumLength(PasswordMaxLength)
            .WithName(_ => localizer["Temporary password"]);
}

internal sealed class CreateTeamMemberRequestValidator : AbstractValidator<CreateTeamMemberRequest>
{
    public CreateTeamMemberRequestValidator(IStringLocalizer<IdentityMessages> localizer)
    {
        RuleFor(request => request.FullName).FullName(localizer);
        RuleFor(request => request.Email).Email(localizer);
        RuleFor(request => request.PhoneNumber).PhoneNumber(localizer);
        RuleFor(request => request.Role).Role(localizer);
        RuleFor(request => request.TemporaryPassword).TemporaryPassword(localizer);
    }
}

internal sealed class UpdateTeamMemberRequestValidator : AbstractValidator<UpdateTeamMemberRequest>
{
    public UpdateTeamMemberRequestValidator(IStringLocalizer<IdentityMessages> localizer)
    {
        RuleFor(request => request.FullName).FullName(localizer);
        RuleFor(request => request.PhoneNumber).PhoneNumber(localizer);
    }
}

internal sealed class ChangeRoleRequestValidator : AbstractValidator<ChangeRoleRequest>
{
    public ChangeRoleRequestValidator(IStringLocalizer<IdentityMessages> localizer) =>
        RuleFor(request => request.Role).Role(localizer);
}

internal sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator(IStringLocalizer<IdentityMessages> localizer) =>
        RuleFor(request => request.TemporaryPassword).TemporaryPassword(localizer);
}
