using FieldOps.Modules.Identity.Application.Registration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FieldOps.Modules.Identity.Controllers;

/// <summary>
/// Returns 404 when self-registration is disabled. Runs before model binding and validation,
/// so a disabled endpoint never reveals itself through validation errors.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequireRegistrationEnabledAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var options = context.HttpContext.RequestServices.GetRequiredService<IOptions<RegistrationOptions>>();
        if (!options.Value.Enabled)
        {
            context.Result = new NotFoundResult();
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
