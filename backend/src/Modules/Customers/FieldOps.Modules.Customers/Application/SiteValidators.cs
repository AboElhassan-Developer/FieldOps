using FieldOps.Modules.Customers.Domain;
using FieldOps.Modules.Customers.Resources;
using FieldOps.SharedKernel.Validation;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace FieldOps.Modules.Customers.Application;

/// <summary>Rules shared by create and update.</summary>
internal sealed class SiteDetailsValidator : AbstractValidator<ISiteDetails>
{
    public SiteDetailsValidator(IStringLocalizer<CustomersMessages> localizer)
    {
        RuleFor(details => details.Label).NotEmpty().MaximumLength(Site.LabelMaxLength)
            .WithName(_ => localizer["Site name"]);
        RuleFor(details => details.AddressLine).NotEmpty().MaximumLength(Site.AddressLineMaxLength)
            .WithName(_ => localizer["Address"]);
        RuleFor(details => details.Area).NotEmpty().MaximumLength(Site.AreaMaxLength)
            .WithName(_ => localizer["Area"]);
        RuleFor(details => details.City).NotEmpty().MaximumLength(Site.CityMaxLength)
            .WithName(_ => localizer["City"]);
        RuleFor(details => details.AccessNotes).MaximumLength(Site.AccessNotesMaxLength)
            .WithName(_ => localizer["Access notes"]);
    }
}

internal sealed class CreateSiteRequestValidator : AbstractValidator<CreateSiteRequest>
{
    public CreateSiteRequestValidator(IStringLocalizer<CustomersMessages> localizer) =>
        Include(new SiteDetailsValidator(localizer));
}

internal sealed class UpdateSiteRequestValidator : AbstractValidator<UpdateSiteRequest>
{
    public UpdateSiteRequestValidator(IStringLocalizer<CustomersMessages> localizer)
    {
        Include(new SiteDetailsValidator(localizer));
        RuleFor(request => request.Version).RowVersion();
    }
}
