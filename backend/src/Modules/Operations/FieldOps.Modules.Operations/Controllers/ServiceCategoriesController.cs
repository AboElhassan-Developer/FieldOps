using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Operations.Application;
using FieldOps.SharedKernel.Paging;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FieldOps.Modules.Operations.Controllers;

/// <summary>
/// Service categories (US-12). Tenant Admins manage them; Dispatchers can read them.
/// Categories of other tenants are reported as not found.
/// </summary>
[Route(ApiRoutes.V1 + "/service-categories")]
[Authorize(Policy = IdentityPolicies.TenantAdminOrDispatcher)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class ServiceCategoriesController(ServiceCategoryService categories) : ApiControllerBase
{
    /// <summary>Searches categories by name, or lists them by name when no term is given.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<ServiceCategoryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Search(
        [FromQuery] ServiceCategorySearchRequest filter, [FromQuery] PageRequest pageRequest, CancellationToken cancellationToken) =>
        Ok(await categories.SearchAsync(filter, pageRequest, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ServiceCategoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await categories.GetAsync(id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Adds an active category. Names are unique per company, ignoring Arabic spelling variants and case.</summary>
    [HttpPost]
    [Authorize(Policy = IdentityPolicies.TenantAdmin)]
    [ProducesResponseType<ServiceCategoryResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Create(CreateServiceCategoryRequest request, CancellationToken cancellationToken)
    {
        var result = await categories.CreateAsync(request, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : Problem(result.Error);
    }

    /// <summary>Renames the category. Returns 409 when the name is taken or someone else changed the category first.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = IdentityPolicies.TenantAdmin)]
    [ProducesResponseType<ServiceCategoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Update(Guid id, UpdateServiceCategoryRequest request, CancellationToken cancellationToken)
    {
        var result = await categories.UpdateAsync(id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Categories are never deleted. Returns 409 while the category has active services.</summary>
    [HttpPost("{id:guid}/deactivate")]
    [Authorize(Policy = IdentityPolicies.TenantAdmin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
    {
        var result = await categories.DeactivateAsync(id, cancellationToken);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }

    [HttpPost("{id:guid}/reactivate")]
    [Authorize(Policy = IdentityPolicies.TenantAdmin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Reactivate(Guid id, CancellationToken cancellationToken)
    {
        var result = await categories.ReactivateAsync(id, cancellationToken);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }
}
