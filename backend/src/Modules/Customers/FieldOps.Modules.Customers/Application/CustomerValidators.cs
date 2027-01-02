using FieldOps.Modules.Customers.Domain;
using FieldOps.Modules.Customers.Resources;
using FieldOps.SharedKernel.Text;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace FieldOps.Modules.Customers.Application;

/// <summary>Rules shared by create and update; the domain normalizes phone numbers after validation.</summary>
internal sealed class CustomerDetailsValidator : AbstractValidator<ICustomerDetails>
{
    private const string PhoneMessage =
        "Enter a phone number with 6 to 15 digits; spaces, '-', '(', ')' and a leading '+' are allowed.";

    public CustomerDetailsValidator(IStringLocalizer<CustomersMessages> localizer)
    {
        RuleFor(details => details.Type).IsInEnum()
            .WithName(_ => localizer["Customer type"]);

        RuleFor(details => details.Name).NotEmpty().MaximumLength(Customer.NameMaxLength)
            .WithName(_ => localizer["Name"]);

        RuleFor(details => details.PrimaryPhone).NotEmpty()
            .Must(PhoneNumbers.IsValid).WithMessage(PhoneMessage)
            .WithName(_ => localizer["Primary phone"]);

        RuleFor(details => details.SecondaryPhone)
            .Must(PhoneNumbers.IsValid).WithMessage(PhoneMessage)
            .When(details => !string.IsNullOrWhiteSpace(details.SecondaryPhone))
            .WithName(_ => localizer["Secondary phone"]);

        RuleFor(details => details.Email).MaximumLength(Customer.EmailMaxLength).EmailAddress()
            .When(details => !string.IsNullOrWhiteSpace(details.Email))
            .WithName(_ => localizer["Email"]);
    }
}

internal sealed class CreateCustomerRequestValidator : AbstractValidator<CreateCustomerRequest>
{
    public CreateCustomerRequestValidator(IStringLocalizer<CustomersMessages> localizer) =>
        Include(new CustomerDetailsValidator(localizer));
}

internal sealed class UpdateCustomerRequestValidator : AbstractValidator<UpdateCustomerRequest>
{
    public UpdateCustomerRequestValidator(IStringLocalizer<CustomersMessages> localizer)
    {
        Include(new CustomerDetailsValidator(localizer));

        RuleFor(request => request.Version).Version(localizer);
    }
}

internal sealed class CustomerSearchRequestValidator : AbstractValidator<CustomerSearchRequest>
{
    public CustomerSearchRequestValidator(IStringLocalizer<CustomersMessages> localizer) =>
        RuleFor(request => request.Search).MaximumLength(CustomerSearchRequest.SearchMaxLength)
            .WithName(_ => localizer["Search"]);
}

internal static class VersionRules
{
    /// <summary>The <c>version</c> the client read must be sent back unchanged.</summary>
    public static void Version<T>(this IRuleBuilder<T, string> rule, IStringLocalizer localizer) =>
        rule.Must(RowVersion.IsValid).WithMessage("The version is missing or not valid. Reload and try again.")
            .WithName(_ => localizer["Version"]);
}

/// <summary>The row version as sent to clients: Base64 of SQL Server's 8-byte <c>rowversion</c>.</summary>
internal static class RowVersion
{
    private const int RowVersionLength = 8;

    public static string ToText(byte[] version) => Convert.ToBase64String(version);

    public static bool IsValid(string? text) => TryParse(text, out _);

    public static bool TryParse(string? text, out byte[] version)
    {
        version = new byte[RowVersionLength];
        return text is not null
            && Convert.TryFromBase64String(text, version, out var written)
            && written == RowVersionLength;
    }
}
