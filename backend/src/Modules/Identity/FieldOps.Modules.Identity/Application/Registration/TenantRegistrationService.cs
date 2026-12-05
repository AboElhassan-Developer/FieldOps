using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Results;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FieldOps.Modules.Identity.Application.Registration;

/// <summary>Registers a tenant together with its first Tenant Admin (US-01).</summary>
public sealed partial class TenantRegistrationService(
    IdentityModuleDbContext dbContext,
    UserManager<User> userManager,
    ILogger<TenantRegistrationService> logger)
{
    public async Task<Result<RegisterTenantResponse>> RegisterAsync(
        RegisterTenantRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        Result<RegisterTenantResponse> result;
        try
        {
            // The tenant, the user and the role assignment are saved in one transaction:
            // if any step fails, nothing is stored.
            result = await dbContext.ExecuteInTransactionAsync(
                token => RegisterInTransactionAsync(request, token),
                cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueConstraintViolation())
        {
            // Two registrations with the same email at the same moment can both pass Identity's
            // duplicate check; the unique index rejects the second one.
            return RegistrationErrors.EmailAlreadyRegistered;
        }

        if (result.IsSuccess)
        {
            LogTenantRegistered(logger, result.Value.TenantId, result.Value.UserId);
        }

        return result;
    }

    private async Task<Result<RegisterTenantResponse>> RegisterInTransactionAsync(
        RegisterTenantRequest request,
        CancellationToken cancellationToken)
    {
        var tenant = Tenant.Register(request.CompanyName, request.TimeZone, request.DefaultLanguage, request.Currency);
        dbContext.Tenants.Add(tenant);
        await dbContext.SaveChangesAsync(cancellationToken);

        var user = User.CreateForTenant(tenant.Id, request.FullName, request.Email, tenant.DefaultLanguage);

        var created = await userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            return ToError(created);
        }

        var roleAssigned = await userManager.AddToRoleAsync(user, IdentityRoles.TenantAdmin);
        if (!roleAssigned.Succeeded)
        {
            throw new InvalidOperationException(
                $"Assigning the {IdentityRoles.TenantAdmin} role failed: {Describe(roleAssigned)}");
        }

        return new RegisterTenantResponse(tenant.Id, user.Id);
    }

    private static Error ToError(IdentityResult result)
    {
        if (result.Errors.Any(error => error.Code is
                nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return RegistrationErrors.EmailAlreadyRegistered;
        }

        // Password policy errors belong to the password field; the rest (e.g. invalid user name) to the email.
        var fieldErrors = result.Errors
            .GroupBy(error => error.Code.StartsWith("Password", StringComparison.Ordinal) ? "password" : "email")
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());

        return Error.Validation(ErrorCodes.ValidationFailed, "One or more validation errors occurred.", fieldErrors);
    }

    private static string Describe(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(error => $"{error.Code}: {error.Description}"));

    [LoggerMessage(Level = LogLevel.Information, Message = "Tenant {TenantId} registered with admin user {UserId}")]
    private static partial void LogTenantRegistered(ILogger logger, Guid tenantId, Guid userId);
}
