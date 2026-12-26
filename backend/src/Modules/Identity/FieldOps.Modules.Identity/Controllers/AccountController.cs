using FieldOps.Modules.Identity.Application.Account;
using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.SharedKernel.Security;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FieldOps.Modules.Identity.Controllers;

/// <summary>Changes the signed-in user makes to their own account.</summary>
[Route(ApiRoutes.V1 + "/[controller]")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
public sealed class AccountController(AccountService account) : ApiControllerBase
{
    /// <summary>
    /// Changes the password and ends all other sessions. Returns a new access token for the current session.
    /// Also replaces a temporary password, so it is allowed before the password has been changed.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize(Policy = AuthorizationPolicies.AllowPendingPasswordChange)]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await account.ChangePasswordAsync(request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Problem(result.Error);
    }

    /// <summary>Sets the preferred language (<c>en</c> or <c>ar</c>), applied from the next sign-in.</summary>
    [HttpPut("language")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> ChangeLanguage(ChangeLanguageRequest request)
    {
        var result = await account.ChangeLanguageAsync(request);
        return result.IsSuccess ? NoContent() : Problem(result.Error);
    }
}
