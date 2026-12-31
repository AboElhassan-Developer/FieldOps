using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Resources;
using FieldOps.SharedKernel.Globalization;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace FieldOps.Modules.Identity.Application.Registration;

/// <summary>
/// Validates the request shape. Password strength is checked by ASP.NET Core Identity's password policy,
/// which is the single source of those rules.
/// </summary>
internal sealed class RegisterTenantRequestValidator : AbstractValidator<RegisterTenantRequest>
{
    private const int EmailMaxLength = 256;
    private const int PasswordMaxLength = 128;

    public RegisterTenantRequestValidator(IStringLocalizer<IdentityMessages> localizer)
    {
        RuleFor(request => request.CompanyName).NotEmpty().MaximumLength(Tenant.NameMaxLength)
            .WithName(_ => localizer["Company name"]);
        RuleFor(request => request.FullName).NotEmpty().MaximumLength(User.FullNameMaxLength)
            .WithName(_ => localizer["Full name"]);
        RuleFor(request => request.Email).NotEmpty().MaximumLength(EmailMaxLength).EmailAddress()
            .WithName(_ => localizer["Email"]);

        // An upper bound keeps password hashing cost predictable.
        RuleFor(request => request.Password).NotEmpty().MaximumLength(PasswordMaxLength)
            .WithName(_ => localizer["Password"]);

        RuleFor(request => request.TimeZone)
            .NotEmpty()
            .Must(IsoCodes.IsIanaTimeZone).WithMessage("Enter a valid IANA time zone, for example 'Africa/Cairo'.")
            .WithName(_ => localizer["Time zone"]);

        RuleFor(request => request.Currency)
            .NotEmpty()
            .Must(IsoCodes.IsCurrencyCode).WithMessage("Enter a valid ISO 4217 currency code, for example 'EGP'.")
            .WithName(_ => localizer["Currency"]);

        RuleFor(request => request.DefaultLanguage)
            .NotEmpty()
            .Must(SupportedLanguages.IsSupported)
            .WithMessage($"Language must be one of: {string.Join(", ", SupportedLanguages.All)}.")
            .WithName(_ => localizer["Default language"]);
    }
}
