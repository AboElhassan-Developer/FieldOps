using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity.Application.Team;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel.Paging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldOps.IntegrationTests.Identity;

public sealed class TeamManagementTests(FieldOpsApiFactory factory)
{
    private const string UsersRoute = "/api/v1/users";
    private const string TemporaryPassword = "Temp0rary1";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public async Task CreateMember_AddsAnActiveMemberWhoMustChangeTheTemporaryPassword()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var email = NewEmail();

        using var response = await admin.Client.PostAsJsonAsync(
            UsersRoute,
            new { fullName = "  Sara Ali ", email, phoneNumber = "+20 100 123 4567", role = "Dispatcher", temporaryPassword = TemporaryPassword },
            CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var member = await ReadAsync<TeamMemberResponse>(response);
        Assert.Equal($"/api/v1/users/{member.Id}", response.Headers.Location?.AbsolutePath);
        Assert.Equal("Sara Ali", member.FullName);
        Assert.Equal("+20 100 123 4567", member.PhoneNumber);
        Assert.Equal(TeamRole.Dispatcher, member.Role);
        Assert.True(member.IsActive);
        Assert.True(member.MustChangePassword);

        // The temporary password works, and the creating admin is recorded.
        using var login = await TestAccounts.LoginAsync(admin.Client, email, TemporaryPassword, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>().Users
            .SingleAsync(user => user.Id == member.Id, CancellationToken);
        Assert.Equal(admin.UserId, stored.CreatedBy);
        Assert.Equal(admin.TenantId, stored.TenantId);
    }

    [Fact]
    public async Task List_ReturnsTheTenantsMembersSortedByNameInPages()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CreateMemberAsync(admin, TeamRole.Technician, fullName: "Adam Technician");

        var firstPage = await GetAsync<PagedResult<TeamMemberResponse>>(admin, $"{UsersRoute}?page=1&pageSize=1");
        var secondPage = await GetAsync<PagedResult<TeamMemberResponse>>(admin, $"{UsersRoute}?page=2&pageSize=1");

        Assert.Equal(2, firstPage.TotalCount);
        Assert.Equal("Adam Technician", Assert.Single(firstPage.Items).FullName);
        Assert.Equal("Company Owner", Assert.Single(secondPage.Items).FullName);
        Assert.Equal(TeamRole.TenantAdmin, secondPage.Items[0].Role);
    }

    [Theory]
    [InlineData("?page=0")]
    [InlineData("?pageSize=101")]
    public async Task List_WithInvalidPage_ReturnsValidationError(string query)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await admin.Client.GetAsync(UsersRoute + query, CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await ReadCodeAsync(response));
    }

    [Fact]
    public async Task CreateMember_WithInvalidInput_ReturnsFieldErrors()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var platformAdminRole = await admin.Client.PostAsJsonAsync(
            UsersRoute,
            new { fullName = "X", email = NewEmail(), role = IdentityRoles.PlatformAdmin, temporaryPassword = TemporaryPassword },
            CancellationToken);
        using var weakPassword = await admin.Client.PostAsJsonAsync(
            UsersRoute,
            new { fullName = "X", email = NewEmail(), phoneNumber = "call me", role = "Technician", temporaryPassword = "weak" },
            CancellationToken);

        // PlatformAdmin is not a team role at all, so the body cannot even be read.
        Assert.Equal(HttpStatusCode.BadRequest, platformAdminRole.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, weakPassword.StatusCode);
        using var problem = JsonDocument.Parse(await weakPassword.Content.ReadAsStringAsync(CancellationToken));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("phoneNumber", out _));
    }

    [Fact]
    public async Task CreateMember_WithWeakTemporaryPassword_ReturnsPasswordErrors()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await admin.Client.PostAsJsonAsync(
            UsersRoute,
            new { fullName = "X", email = NewEmail(), role = "Technician", temporaryPassword = "password" },
            CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("temporaryPassword", out _));
    }

    [Fact]
    public async Task CreateMember_WithAnEmailUsedByAnotherCompany_ReturnsConflict()
    {
        using var otherAdmin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await admin.Client.PostAsJsonAsync(
            UsersRoute,
            new { fullName = "X", email = otherAdmin.Email, role = "Technician", temporaryPassword = TemporaryPassword },
            CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("email_already_registered", await ReadCodeAsync(response));
    }

    [Fact]
    public async Task UpdateAndChangeRole_ChangeTheMember()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var (member, email) = await CreateMemberAsync(admin, TeamRole.Dispatcher);

        using var update = await admin.Client.PutAsJsonAsync(
            $"{UsersRoute}/{member.Id}", new { fullName = "Renamed Member", phoneNumber = (string?)null }, CancellationToken);
        using var role = await admin.Client.PutAsJsonAsync(
            $"{UsersRoute}/{member.Id}/role", new { role = "Technician" }, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await ReadAsync<TeamMemberResponse>(update);
        Assert.Equal("Renamed Member", updated.FullName);
        Assert.Null(updated.PhoneNumber);
        Assert.Equal(TeamRole.Technician, (await ReadAsync<TeamMemberResponse>(role)).Role);

        // New tokens carry the new role.
        using var memberClient = await TestAccounts.SignInAsync(factory, email, TemporaryPassword, CancellationToken);
        using var me = await memberClient.GetAsync("/api/v1/auth/me", CancellationToken);
        Assert.Contains(IdentityRoles.Technician, (await me.Content.ReadAsStringAsync(CancellationToken)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonAdmins_AreForbidden()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var (_, email) = await CreateMemberAsync(admin, TeamRole.Dispatcher);
        using var dispatcher = await TestAccounts.SignInAsync(factory, email, TemporaryPassword, CancellationToken);

        using var list = await dispatcher.GetAsync(UsersRoute, CancellationToken);
        using var create = await dispatcher.PostAsJsonAsync(
            UsersRoute, new { fullName = "X", email = NewEmail(), role = "Technician", temporaryPassword = TemporaryPassword }, CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task MembersOfAnotherTenant_CannotBeSeenOrChanged()
    {
        using var adminA = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var (memberOfA, _) = await CreateMemberAsync(adminA, TeamRole.Technician);
        using var adminB = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var target = $"{UsersRoute}/{memberOfA.Id}";

        HttpResponseMessage[] responses =
        [
            await adminB.Client.GetAsync(target, CancellationToken),
            await adminB.Client.PutAsJsonAsync(target, new { fullName = "Hijacked" }, CancellationToken),
            await adminB.Client.PutAsJsonAsync($"{target}/role", new { role = "TenantAdmin" }, CancellationToken),
            await adminB.Client.PostAsync($"{target}/deactivate", content: null, CancellationToken),
            await adminB.Client.PostAsync($"{target}/reactivate", content: null, CancellationToken),
            await adminB.Client.PostAsJsonAsync($"{target}/reset-password", new { temporaryPassword = TemporaryPassword }, CancellationToken),
        ];

        try
        {
            // Not found rather than forbidden, so ids of other tenants' users are not confirmed.
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        var listOfB = await GetAsync<PagedResult<TeamMemberResponse>>(adminB, UsersRoute);
        Assert.DoesNotContain(listOfB.Items, member => member.Id == memberOfA.Id);

        var unchanged = await GetAsync<TeamMemberResponse>(adminA, target);
        Assert.Equal(TeamRole.Technician, unchanged.Role);
        Assert.True(unchanged.IsActive);
    }

    [Fact]
    public async Task Deactivate_BlocksSignInAndEndsSessions_AndReactivateRestoresAccess()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var (member, email) = await CreateMemberAsync(admin, TeamRole.Technician);
        using (var signIn = await TestAccounts.LoginAsync(admin.Client, email, TemporaryPassword, CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        }

        using var deactivate = await admin.Client.PostAsync($"{UsersRoute}/{member.Id}/deactivate", null, CancellationToken);
        using var blocked = await TestAccounts.LoginAsync(admin.Client, email, TemporaryPassword, CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal(0, await CountActiveSessionsAsync(member.Id));

        using var reactivate = await admin.Client.PostAsync($"{UsersRoute}/{member.Id}/reactivate", null, CancellationToken);
        using var allowed = await TestAccounts.LoginAsync(admin.Client, email, TemporaryPassword, CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, reactivate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Admin_CannotDeactivateThemselves_OrRemoveTheLastActiveTenantAdmin()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var deactivateSelf = await admin.Client.PostAsync($"{UsersRoute}/{admin.UserId}/deactivate", null, CancellationToken);
        using var demoteSelf = await admin.Client.PutAsJsonAsync(
            $"{UsersRoute}/{admin.UserId}/role", new { role = "Dispatcher" }, CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, deactivateSelf.StatusCode);
        Assert.Equal("cannot_deactivate_self", await ReadCodeAsync(deactivateSelf));
        Assert.Equal(HttpStatusCode.Conflict, demoteSelf.StatusCode);
        Assert.Equal("last_tenant_admin", await ReadCodeAsync(demoteSelf));

        // With a second active admin, demoting is allowed.
        await CreateMemberAsync(admin, TeamRole.TenantAdmin);
        using var demoteWithAnotherAdmin = await admin.Client.PutAsJsonAsync(
            $"{UsersRoute}/{admin.UserId}/role", new { role = "Dispatcher" }, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, demoteWithAnotherAdmin.StatusCode);
    }

    [Fact]
    public async Task TwoAdminsDeactivatingEachOtherAtOnce_LeaveOneActiveAdmin()
    {
        using var firstAdmin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var (secondAdminMember, secondAdminEmail) = await CreateMemberAsync(firstAdmin, TeamRole.TenantAdmin);
        using var secondAdmin = await TestAccounts.SignInAsync(factory, secondAdminEmail, TemporaryPassword, CancellationToken);
        await TestAccounts.ChangePasswordAsync(secondAdmin, TemporaryPassword, "Perm4nentPassword", CancellationToken);

        var responses = await Task.WhenAll(
            firstAdmin.Client.PostAsync($"{UsersRoute}/{secondAdminMember.Id}/deactivate", null, CancellationToken),
            secondAdmin.PostAsync($"{UsersRoute}/{firstAdmin.UserId}/deactivate", null, CancellationToken));

        try
        {
            var statusCodes = responses.Select(response => response.StatusCode).Order().ToArray();
            Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], statusCodes);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        var team = await GetAsync<PagedResult<TeamMemberResponse>>(firstAdmin, UsersRoute);
        Assert.Single(team.Items, member => member.Role == TeamRole.TenantAdmin && member.IsActive);
    }

    [Fact]
    public async Task ResetPassword_SetsANewTemporaryPasswordUnlocksAndEndsSessions()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var (member, email) = await CreateMemberAsync(admin, TeamRole.Technician);
        using (var signIn = await TestAccounts.LoginAsync(admin.Client, email, TemporaryPassword, CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await TestAccounts.LoginAsync(admin.Client, email, "Wr0ngPassword", CancellationToken);
        }

        const string newPassword = "N3wTemporary";
        using var reset = await admin.Client.PostAsJsonAsync(
            $"{UsersRoute}/{member.Id}/reset-password", new { temporaryPassword = newPassword }, CancellationToken);
        using var oldPassword = await TestAccounts.LoginAsync(admin.Client, email, TemporaryPassword, CancellationToken);
        using var newLogin = await TestAccounts.LoginAsync(admin.Client, email, newPassword, CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        Assert.True((await GetAsync<TeamMemberResponse>(admin, $"{UsersRoute}/{member.Id}")).MustChangePassword);

        // Only the session started after the reset is active.
        Assert.Equal(1, await CountActiveSessionsAsync(member.Id));
    }

    [Fact]
    public async Task ResetPassword_OfOwnAccount_IsRejected()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await admin.Client.PostAsJsonAsync(
            $"{UsersRoute}/{admin.UserId}/reset-password", new { temporaryPassword = TemporaryPassword }, CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("use_change_password", await ReadCodeAsync(response));
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static string NewEmail() => $"member.{Guid.NewGuid():N}@example.com";

    private static async Task<(TeamMemberResponse Member, string Email)> CreateMemberAsync(
        SignedInUser admin, TeamRole role, string fullName = "Team Member")
    {
        var email = NewEmail();
        using var response = await admin.Client.PostAsJsonAsync(
            UsersRoute,
            new { fullName, email, role = role.ToString(), temporaryPassword = TemporaryPassword },
            CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadAsync<TeamMemberResponse>(response), email);
    }

    private static Task<T> GetAsync<T>(SignedInUser user, string route) => GetAsync<T>(user.Client, route);

    private static async Task<T> GetAsync<T>(HttpClient client, string route)
    {
        using var response = await client.GetAsync(route, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync<T>(response);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<T>(Json, CancellationToken)
        ?? throw new InvalidOperationException("The response has no body.");

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        return problem.RootElement.GetProperty("code").GetString();
    }

    private async Task<int> CountActiveSessionsAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>().RefreshTokens
            .CountAsync(token => token.UserId == userId && token.RevokedAt == null, CancellationToken);
    }
}
