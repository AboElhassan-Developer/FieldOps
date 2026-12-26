using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.Modules.Identity.Application.Registration;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel.Paging;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Results;
using FieldOps.SharedKernel.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.Modules.Identity.Application.Team;

/// <summary>
/// Team management for Tenant Admins (US-04). Users are not filtered by tenant automatically
/// (sign-in looks them up across tenants), so every query here filters by the admin's tenant explicitly.
/// </summary>
public sealed class TeamService(
    IdentityModuleDbContext dbContext,
    UserManager<User> userManager,
    SessionService sessions,
    ICurrentUser currentUser)
{
    private const string TemporaryPasswordField = "temporaryPassword";

    private Guid TenantId => currentUser.TenantId
        ?? throw new InvalidOperationException("Team management requires a user that belongs to a tenant.");

    public async Task<PagedResult<TeamMemberResponse>> ListAsync(PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);

        var members = MembersOfTenant();
        var totalCount = await members.CountAsync(cancellationToken);
        var items = await members
            .OrderBy(member => member.FullName)
            .ThenBy(member => member.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<TeamMemberResponse>(
            items.Select(ToResponse).ToList(), page.Page, page.PageSize, totalCount);
    }

    public async Task<Result<TeamMemberResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var member = await MembersOfTenant().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        return member is null ? TeamErrors.MemberNotFound : ToResponse(member);
    }

    public async Task<Result<TeamMemberResponse>> CreateAsync(CreateTeamMemberRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            var created = await dbContext.ExecuteInTransactionAsync<Result<Guid>>(
                async token =>
                {
                    var language = await dbContext.Tenants
                        .Where(tenant => tenant.Id == TenantId)
                        .Select(tenant => tenant.DefaultLanguage)
                        .SingleAsync(token);

                    var user = User.CreateForTenant(
                        TenantId, request.FullName, request.Email, language, request.PhoneNumber, mustChangePassword: true);

                    var result = await userManager.CreateAsync(user, request.TemporaryPassword);
                    if (!result.Succeeded)
                    {
                        return IdentityResultErrors.ToError(result, TemporaryPasswordField);
                    }

                    await EnsureSucceeded(userManager.AddToRoleAsync(user, request.Role.ToRoleName()));
                    return user.Id;
                },
                cancellationToken);

            return created.IsFailure ? created.Error : await GetAsync(created.Value, cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueConstraintViolation())
        {
            return RegistrationErrors.EmailAlreadyRegistered;
        }
    }

    public async Task<Result<TeamMemberResponse>> UpdateAsync(
        Guid id, UpdateTeamMemberRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await FindUserAsync(id, cancellationToken);
        if (user is null)
        {
            return TeamErrors.MemberNotFound;
        }

        user.UpdateDetails(request.FullName, request.PhoneNumber);
        var result = await userManager.UpdateAsync(user);

        return result.Succeeded
            ? await GetAsync(id, cancellationToken)
            : IdentityResultErrors.ToError(result, TemporaryPasswordField);
    }

    public async Task<Result<TeamMemberResponse>> ChangeRoleAsync(
        Guid id, ChangeRoleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var changed = await dbContext.ExecuteInTransactionAsync<Result>(
            async token =>
            {
                await LockTenantAsync(token);

                var user = await FindUserAsync(id, token);
                if (user is null)
                {
                    return TeamErrors.MemberNotFound;
                }

                var currentRole = await GetRoleNameAsync(user);
                var newRole = request.Role.ToRoleName();
                if (currentRole == newRole)
                {
                    return Result.Success();
                }

                if (currentRole == IdentityRoles.TenantAdmin && user.IsActive && !await AnotherActiveAdminExistsAsync(user.Id, token))
                {
                    return TeamErrors.LastTenantAdmin;
                }

                var removed = await userManager.RemoveFromRoleAsync(user, currentRole);
                if (!removed.Succeeded)
                {
                    return IdentityResultErrors.ToError(removed, TemporaryPasswordField);
                }

                await EnsureSucceeded(userManager.AddToRoleAsync(user, newRole));
                return Result.Success();
            },
            cancellationToken);

        // Existing access tokens keep the old role until they expire; the next refresh reads the new role.
        return changed.IsFailure ? changed.Error : await GetAsync(id, cancellationToken);
    }

    public Task<Result> DeactivateAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.ExecuteInTransactionAsync<Result>(
            async token =>
            {
                if (id == currentUser.UserId)
                {
                    return TeamErrors.CannotDeactivateSelf;
                }

                await LockTenantAsync(token);

                var user = await FindUserAsync(id, token);
                if (user is null)
                {
                    return TeamErrors.MemberNotFound;
                }

                if (!user.IsActive)
                {
                    return Result.Success();
                }

                if (await GetRoleNameAsync(user) == IdentityRoles.TenantAdmin && !await AnotherActiveAdminExistsAsync(user.Id, token))
                {
                    return TeamErrors.LastTenantAdmin;
                }

                user.Deactivate();
                var result = await userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    return IdentityResultErrors.ToError(result, TemporaryPasswordField);
                }

                await sessions.EndAllForUserAsync(user.Id, token);
                return Result.Success();
            },
            cancellationToken);

    public async Task<Result> ReactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await FindUserAsync(id, cancellationToken);
        if (user is null)
        {
            return TeamErrors.MemberNotFound;
        }

        user.Reactivate();
        var result = await userManager.UpdateAsync(user);
        return result.Succeeded ? Result.Success() : IdentityResultErrors.ToError(result, TemporaryPasswordField);
    }

    public Task<Result> ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return dbContext.ExecuteInTransactionAsync<Result>(
            async token =>
            {
                if (id == currentUser.UserId)
                {
                    return TeamErrors.UseChangePassword;
                }

                var user = await FindUserAsync(id, token);
                if (user is null)
                {
                    return TeamErrors.MemberNotFound;
                }

                await EnsureSucceeded(userManager.RemovePasswordAsync(user));
                var added = await userManager.AddPasswordAsync(user, request.TemporaryPassword);
                if (!added.Succeeded)
                {
                    return IdentityResultErrors.ToError(added, TemporaryPasswordField);
                }

                // A reset also unlocks an account locked by failed sign-in attempts.
                user.RequirePasswordChange();
                await EnsureSucceeded(userManager.SetLockoutEndDateAsync(user, null));
                await EnsureSucceeded(userManager.ResetAccessFailedCountAsync(user));

                await sessions.EndAllForUserAsync(user.Id, token);
                return Result.Success();
            },
            cancellationToken);
    }

    private IQueryable<MemberRow> MembersOfTenant() =>
        from user in dbContext.Users
        where user.TenantId == TenantId
        join userRole in dbContext.UserRoles on user.Id equals userRole.UserId
        join role in dbContext.Roles on userRole.RoleId equals role.Id
        select new MemberRow
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email!,
            PhoneNumber = user.PhoneNumber,
            RoleName = role.Name!,
            IsActive = user.IsActive,
            MustChangePassword = user.MustChangePassword,
            CreatedAt = user.CreatedAt,
        };

    private Task<User?> FindUserAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Users.SingleOrDefaultAsync(user => user.Id == id && user.TenantId == TenantId, cancellationToken);

    private async Task<string> GetRoleNameAsync(User user) => (await userManager.GetRolesAsync(user)).Single();

    private Task<bool> AnotherActiveAdminExistsAsync(Guid exceptUserId, CancellationToken cancellationToken) =>
        MembersOfTenant().AnyAsync(
            member => member.Id != exceptUserId && member.IsActive && member.RoleName == IdentityRoles.TenantAdmin,
            cancellationToken);

    // Serializes admin-count checks per tenant: two admins demoting or deactivating each other at the same time
    // cannot both pass the "another active admin exists" check.
    private Task LockTenantAsync(CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [identity].[Tenants] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {TenantId}",
            cancellationToken);

    private static async Task EnsureSucceeded(Task<IdentityResult> operation)
    {
        var result = await operation;
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Identity operation failed: " + string.Join("; ", result.Errors.Select(error => $"{error.Code}: {error.Description}")));
        }
    }

    private static TeamMemberResponse ToResponse(MemberRow member) => new(
        member.Id,
        member.FullName,
        member.Email,
        member.PhoneNumber,
        TeamRoles.FromRoleName(member.RoleName),
        member.IsActive,
        member.MustChangePassword,
        member.CreatedAt);

    // Initialized with property setters (not a constructor) so EF Core can filter and sort on it in SQL.
    private sealed class MemberRow
    {
        public Guid Id { get; init; }

        public string FullName { get; init; } = string.Empty;

        public string Email { get; init; } = string.Empty;

        public string? PhoneNumber { get; init; }

        public string RoleName { get; init; } = string.Empty;

        public bool IsActive { get; init; }

        public bool MustChangePassword { get; init; }

        public DateTimeOffset CreatedAt { get; init; }
    }
}

internal static class TeamErrors
{
    public static readonly Error MemberNotFound = Error.NotFound(
        "user_not_found",
        "The team member was not found.");

    public static readonly Error CannotDeactivateSelf = Error.Conflict(
        "cannot_deactivate_self",
        "You cannot deactivate your own account.");

    public static readonly Error LastTenantAdmin = Error.Conflict(
        "last_tenant_admin",
        "The company must keep at least one active Tenant Admin.");

    public static readonly Error UseChangePassword = Error.Conflict(
        "use_change_password",
        "Use change password to change your own password.");
}
