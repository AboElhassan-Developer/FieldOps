using FieldOps.Modules.Identity.Application.Team;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.SharedKernel.Paging;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FieldOps.Modules.Identity.Controllers;

/// <summary>Team management for Tenant Admins (US-04). Members of other tenants are reported as not found.</summary>
[Route(ApiRoutes.V1 + "/[controller]")]
[Authorize(Policy = IdentityPolicies.TenantAdmin)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class UsersController(TeamService team) : ApiControllerBase
{
    /// <summary>Lists the company's team members, sorted by name.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<TeamMemberResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List([FromQuery] PageRequest pageRequest, CancellationToken cancellationToken) =>
        Ok(await team.ListAsync(pageRequest, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<TeamMemberResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await team.GetAsync(id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Adds a team member with a temporary password, which must be changed on first sign-in.</summary>
    [HttpPost]
    [ProducesResponseType<TeamMemberResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Create(CreateTeamMemberRequest request, CancellationToken cancellationToken)
    {
        var result = await team.CreateAsync(request, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : Problem(result.Error);
    }

    /// <summary>Updates a member's name and phone number. The email cannot be changed.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<TeamMemberResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Update(Guid id, UpdateTeamMemberRequest request, CancellationToken cancellationToken)
    {
        var result = await team.UpdateAsync(id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Changes a member's role. The company must keep at least one active Tenant Admin.</summary>
    [HttpPut("{id:guid}/role")]
    [ProducesResponseType<TeamMemberResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ChangeRole(Guid id, ChangeRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await team.ChangeRoleAsync(id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Blocks the member from signing in and ends their sessions; their history is kept.</summary>
    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
    {
        var result = await team.DeactivateAsync(id, cancellationToken);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }

    [HttpPost("{id:guid}/reactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Reactivate(Guid id, CancellationToken cancellationToken)
    {
        var result = await team.ReactivateAsync(id, cancellationToken);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }

    /// <summary>
    /// Sets a new temporary password, unlocks the account and ends the member's sessions.
    /// Admins change their own password through the change password endpoint.
    /// </summary>
    [HttpPost("{id:guid}/reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ResetPassword(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await team.ResetPasswordAsync(id, request, cancellationToken);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }
}
