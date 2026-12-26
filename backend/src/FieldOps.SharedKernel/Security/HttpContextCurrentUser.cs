using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace FieldOps.SharedKernel.Security;

/// <summary>Reads the current user from the claims of the authenticated request.</summary>
public sealed class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId => IsAuthenticated && Guid.TryParse(Principal!.FindFirstValue(FieldOpsClaimTypes.UserId), out var id)
        ? id
        : throw new InvalidOperationException("The current request has no authenticated user.");

    public Guid? TenantId => Guid.TryParse(Principal?.FindFirstValue(FieldOpsClaimTypes.TenantId), out var id)
        ? id
        : null;

    public Guid? SessionId => Guid.TryParse(Principal?.FindFirstValue(FieldOpsClaimTypes.SessionId), out var id)
        ? id
        : null;

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(FieldOpsClaimTypes.Role).Select(claim => claim.Value).ToArray() ?? [];

    public bool IsInRole(string role) => Principal?.HasClaim(FieldOpsClaimTypes.Role, role) == true;
}
