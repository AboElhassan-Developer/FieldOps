using FieldOps.Modules.Customers.Application;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FieldOps.Modules.Customers.Controllers;

/// <summary>
/// Service locations of a customer (US-10), for Tenant Admins and Dispatchers. A site is found only under its own
/// customer; customers of other tenants are reported as not found.
/// </summary>
[Route(ApiRoutes.V1 + "/customers/{customerId:guid}/sites")]
[Authorize(Policy = IdentityPolicies.TenantAdminOrDispatcher)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
public sealed class CustomerSitesController(SiteService sites) : ApiControllerBase
{
    /// <summary>
    /// Lists all sites of the customer, at most 50: the default first, then active sites, then by name.
    /// Not paged, so the whole list can be offered when choosing a site for a work order.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SiteResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid customerId, CancellationToken cancellationToken)
    {
        var result = await sites.ListAsync(customerId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    [HttpGet("{siteId:guid}")]
    [ProducesResponseType<SiteResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid customerId, Guid siteId, CancellationToken cancellationToken)
    {
        var result = await sites.GetAsync(customerId, siteId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Adds an active site. The customer's first active site becomes the default.</summary>
    [HttpPost]
    [ProducesResponseType<SiteResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Create(Guid customerId, CreateSiteRequest request, CancellationToken cancellationToken)
    {
        var result = await sites.CreateAsync(customerId, request, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { customerId, siteId = result.Value.Id }, result.Value)
            : Problem(result.Error);
    }

    /// <summary>Replaces the site's details. Returns 409 when someone else changed the site first.</summary>
    [HttpPut("{siteId:guid}")]
    [ProducesResponseType<SiteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Update(
        Guid customerId, Guid siteId, UpdateSiteRequest request, CancellationToken cancellationToken)
    {
        var result = await sites.UpdateAsync(customerId, siteId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Makes an active site the default; the previous default is no longer the default.</summary>
    [HttpPost("{siteId:guid}/set-default")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SetDefault(Guid customerId, Guid siteId, CancellationToken cancellationToken)
    {
        var result = await sites.SetDefaultAsync(customerId, siteId, cancellationToken);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }

    /// <summary>Sites are never deleted. A deactivated default site is no longer the default.</summary>
    [HttpPost("{siteId:guid}/deactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Deactivate(Guid customerId, Guid siteId, CancellationToken cancellationToken)
    {
        var result = await sites.DeactivateAsync(customerId, siteId, cancellationToken);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }

    /// <summary>The site becomes the default when the customer has no default.</summary>
    [HttpPost("{siteId:guid}/reactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Reactivate(Guid customerId, Guid siteId, CancellationToken cancellationToken)
    {
        var result = await sites.ReactivateAsync(customerId, siteId, cancellationToken);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }
}
