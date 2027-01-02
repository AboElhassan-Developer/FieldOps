using FieldOps.Modules.Operations.Domain;
using FieldOps.Modules.Operations.Resources;
using FieldOps.SharedKernel.Validation;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace FieldOps.Modules.Operations.Application;

internal sealed class CreateServiceCategoryRequestValidator : AbstractValidator<CreateServiceCategoryRequest>
{
    public CreateServiceCategoryRequestValidator(IStringLocalizer<OperationsMessages> localizer) =>
        RuleFor(request => request.Name).NotEmpty().MaximumLength(ServiceCategory.NameMaxLength)
            .WithName(_ => localizer["Name"]);
}

internal sealed class UpdateServiceCategoryRequestValidator : AbstractValidator<UpdateServiceCategoryRequest>
{
    public UpdateServiceCategoryRequestValidator(IStringLocalizer<OperationsMessages> localizer)
    {
        RuleFor(request => request.Name).NotEmpty().MaximumLength(ServiceCategory.NameMaxLength)
            .WithName(_ => localizer["Name"]);

        RuleFor(request => request.Version).RowVersion();
    }
}

internal sealed class ServiceCategorySearchRequestValidator : AbstractValidator<ServiceCategorySearchRequest>
{
    public ServiceCategorySearchRequestValidator(IStringLocalizer<OperationsMessages> localizer) =>
        RuleFor(request => request.Search).MaximumLength(ServiceCategorySearchRequest.SearchMaxLength)
            .WithName(_ => localizer["Search"]);
}

/// <summary>Rules shared by create and update. Whether the category exists and is active is checked when saving.</summary>
internal sealed class ServiceDetailsValidator : AbstractValidator<IServiceDetails>
{
    public ServiceDetailsValidator(IStringLocalizer<OperationsMessages> localizer)
    {
        RuleFor(details => details.CategoryId).NotEmpty()
            .WithName(_ => localizer["Category"]);

        RuleFor(details => details.Name).NotEmpty().MaximumLength(Service.NameMaxLength)
            .WithName(_ => localizer["Name"]);

        // A price with more decimals is rejected, never rounded silently.
        RuleFor(details => details.DefaultPrice).GreaterThanOrEqualTo(0)
            .PrecisionScale(Service.PricePrecision, Service.PriceScale, ignoreTrailingZeros: true)
            .WithName(_ => localizer["Default price"]);

        RuleFor(details => details.EstimatedDurationMinutes)
            .InclusiveBetween(Service.MinDurationMinutes, Service.MaxDurationMinutes)
            .WithName(_ => localizer["Estimated duration (minutes)"]);
    }
}

internal sealed class CreateServiceRequestValidator : AbstractValidator<CreateServiceRequest>
{
    public CreateServiceRequestValidator(IStringLocalizer<OperationsMessages> localizer) =>
        Include(new ServiceDetailsValidator(localizer));
}

internal sealed class UpdateServiceRequestValidator : AbstractValidator<UpdateServiceRequest>
{
    public UpdateServiceRequestValidator(IStringLocalizer<OperationsMessages> localizer)
    {
        Include(new ServiceDetailsValidator(localizer));

        RuleFor(request => request.Version).RowVersion();
    }
}

internal sealed class ServiceSearchRequestValidator : AbstractValidator<ServiceSearchRequest>
{
    public ServiceSearchRequestValidator(IStringLocalizer<OperationsMessages> localizer) =>
        RuleFor(request => request.Search).MaximumLength(ServiceSearchRequest.SearchMaxLength)
            .WithName(_ => localizer["Search"]);
}
