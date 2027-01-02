using FieldOps.Modules.Customers.Domain;
using FieldOps.Modules.Customers.Resources;
using FieldOps.SharedKernel.Text;
using FieldOps.SharedKernel.Validation;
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

        RuleFor(request => request.Version).RowVersion();
    }
}

internal sealed class CustomerSearchRequestValidator : AbstractValidator<CustomerSearchRequest>
{
    public CustomerSearchRequestValidator(IStringLocalizer<CustomersMessages> localizer) =>
        RuleFor(request => request.Search).MaximumLength(CustomerSearchRequest.SearchMaxLength)
            .WithName(_ => localizer["Search"]);
}
