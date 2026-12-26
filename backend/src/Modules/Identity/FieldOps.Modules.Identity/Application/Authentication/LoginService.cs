using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FieldOps.Modules.Identity.Application.Authentication;

/// <summary>Signs a user in with email and password and issues an access token (US-02).</summary>
public sealed partial class LoginService(
    UserManager<User> userManager,
    IdentityModuleDbContext dbContext,
    AccessTokenIssuer tokenIssuer,
    ILogger<LoginService> logger)
{
    private const string TokenType = "Bearer";

    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            // Hash anyway so an unknown email takes about as long as a wrong password,
            // and response times do not reveal which emails are registered.
            userManager.PasswordHasher.HashPassword(new User(), request.Password);
            return LoginErrors.InvalidCredentials;
        }

        var passwordIsValid = await userManager.CheckPasswordAsync(user, request.Password);

        // Account details (locked, deactivated, suspended) are revealed only to callers who know the password.
        if (await userManager.IsLockedOutAsync(user))
        {
            return passwordIsValid ? LoginErrors.AccountLocked : LoginErrors.InvalidCredentials;
        }

        if (!passwordIsValid)
        {
            await userManager.AccessFailedAsync(user);
            LogFailedSignIn(logger, user.Id);
            return LoginErrors.InvalidCredentials;
        }

        if (await userManager.GetAccessFailedCountAsync(user) > 0)
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }

        if (!user.IsActive)
        {
            return LoginErrors.UserDeactivated;
        }

        if (user.TenantId is { } tenantId && await IsTenantSuspendedAsync(tenantId, cancellationToken))
        {
            return LoginErrors.TenantSuspended;
        }

        var roles = await userManager.GetRolesAsync(user);
        var token = tokenIssuer.Issue(user, roles);

        LogSignedIn(logger, user.Id);
        return new LoginResponse(token.Value, TokenType, (int)token.Lifetime.TotalSeconds);
    }

    private Task<bool> IsTenantSuspendedAsync(Guid tenantId, CancellationToken cancellationToken) =>
        dbContext.Tenants.AnyAsync(
            tenant => tenant.Id == tenantId && tenant.Status == TenantStatus.Suspended,
            cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} signed in")]
    private static partial void LogSignedIn(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed sign-in attempt for user {UserId}")]
    private static partial void LogFailedSignIn(ILogger logger, Guid userId);
}
