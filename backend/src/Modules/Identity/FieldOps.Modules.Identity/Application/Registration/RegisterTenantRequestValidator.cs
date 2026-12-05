using FieldOps.Modules.Identity.Domain;
using FieldOps.SharedKernel.Globalization;
using FluentValidation;

namespace FieldOps.Modules.Identity.Application.Registration;

/// <summary>
/// Validates the request shape. Password strength is checked by ASP.NET Core Identity's password policy,
/// which is the single source of those rules.
/// </summary>
internal sealed class RegisterTenantRequestValidator : AbstractValidator<RegisterTenantRequest>
{
    private const int EmailMaxLength = 256;
    private const int PasswordMaxLength = 128;

    public RegisterTenantRequestValidator()
    {
        RuleFor(request => request.CompanyName).NotEmpty().MaximumLength(Tenant.NameMaxLength);
        RuleFor(request => request.FullName).NotEmpty().MaximumLength(User.FullNameMaxLength);
        RuleFor(request => request.Email).NotEmpty().MaximumLength(EmailMaxLength).EmailAddress();

        // An upper bound keeps password hashing cost predictable.
        RuleFor(request => request.Password).NotEmpty().MaximumLength(PasswordMaxLength);

        RuleFor(request => request.TimeZone)
            .NotEmpty()
            .Must(IsoCodes.IsIanaTimeZone).WithMessage("'{PropertyValue}' is not a valid IANA time zone, e.g. 'Africa/Cairo'.");

        RuleFor(request => request.Currency)
            .NotEmpty()
            .Must(IsoCodes.IsCurrencyCode).WithMessage("'{PropertyValue}' is not a valid ISO 4217 currency code, e.g. 'EGP'.");

        RuleFor(request => request.DefaultLanguage)
            .NotEmpty()
            .Must(SupportedLanguages.IsSupported)
            .WithMessage($"Language must be one of: {string.Join(", ", SupportedLanguages.All)}.");
    }
}
