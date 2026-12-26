using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.Modules.Identity.Application.Registration;
using FieldOps.Modules.Identity.Infrastructure.RateLimiting;
using FieldOps.SharedKernel.Security;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FieldOps.Modules.Identity.Controllers;

[Route(ApiRoutes.V1 + "/[controller]")]
public sealed class AuthController : ApiControllerBase
{
    /// <summary>Registers a company and its first administrator, who can sign in immediately.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(IdentityRateLimitPolicies.Registration)]
    [ProducesResponseType<RegisterTenantResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Register(
        RegisterTenantRequest request,
        [FromServices] TenantRegistrationService registration,
        CancellationToken cancellationToken)
    {
        var result = await registration.RegisterAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : Problem(result.Error);
    }

    /// <summary>Signs in with email and password and returns a short-lived access token.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(IdentityRateLimitPolicies.Login)]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Login(
        LoginRequest request,
        [FromServices] LoginService login,
        CancellationToken cancellationToken)
    {
        var result = await login.LoginAsync(request, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Returns the signed-in user's profile.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<IActionResult> Me([FromServices] UserProfileService profiles, [FromServices] ICurrentUser currentUser)
    {
        var result = await profiles.GetAsync(currentUser.UserId);

        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }
}
