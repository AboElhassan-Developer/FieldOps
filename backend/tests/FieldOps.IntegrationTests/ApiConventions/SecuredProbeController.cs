using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Mvc;

namespace FieldOps.IntegrationTests.ApiConventions;

/// <summary>
/// Test-only endpoint with no authorization attributes at all. It must still require authentication,
/// proving that endpoints are secure by default.
/// </summary>
[Route(ApiRoutes.V1 + "/[controller]")]
public sealed class SecuredProbeController : ApiControllerBase
{
    [HttpGet]
    public IActionResult Get() => NoContent();
}
