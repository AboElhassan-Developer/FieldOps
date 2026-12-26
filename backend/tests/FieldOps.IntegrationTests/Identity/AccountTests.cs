using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity.Application.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.Net.Http.Headers;

namespace FieldOps.IntegrationTests.Identity;

public sealed class AccountTests(FieldOpsApiFactory factory)
{
    private const string ChangePasswordRoute = "/api/v1/account/change-password";
    private const string TemporaryPassword = "Temp0rary1";
    private const string NewPassword = "N3wPermanent";

    [Fact]
    public async Task ChangePassword_EndsOtherSessionsAndKeepsTheCurrentOne()
    {
        using var client = CreateHttpsClient();
        var (registration, _) = await TestAccounts.RegisterAsync(client, CancellationToken);
        var current = await SignInAsync(client, registration.Email, registration.Password);
        var other = await SignInAsync(client, registration.Email, registration.Password);

        using var change = await PostWithTokenAsync(
            client, ChangePasswordRoute, current.AccessToken,
            new { currentPassword = registration.Password, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        var newToken = (await change.Content.ReadFromJsonAsync<LoginResponse>(CancellationToken))!;
        Assert.False(newToken.MustChangePassword);
        Assert.Equal(SessionIdOf(current.AccessToken), SessionIdOf(newToken.AccessToken));

        using var oldPasswordLogin = await TestAccounts.LoginAsync(client, registration.Email, registration.Password, CancellationToken);
        using var newPasswordLogin = await TestAccounts.LoginAsync(client, registration.Email, NewPassword, CancellationToken);
        using var currentRefresh = await RefreshAsync(client, current.RefreshToken);
        using var otherRefresh = await RefreshAsync(client, other.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, oldPasswordLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newPasswordLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, currentRefresh.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, otherRefresh.StatusCode);

        // The session id stays the same across refreshes.
        var refreshed = (await currentRefresh.Content.ReadFromJsonAsync<LoginResponse>(CancellationToken))!;
        Assert.Equal(SessionIdOf(current.AccessToken), SessionIdOf(refreshed.AccessToken));
    }

    [Theory]
    [InlineData("Wr0ngCurrent", NewPassword, "currentPassword")]
    [InlineData(TestAccounts.Password, "weak", "newPassword")]
    [InlineData(TestAccounts.Password, TestAccounts.Password, "newPassword")]
    public async Task ChangePassword_WithInvalidPasswords_ReturnsFieldError(string currentPassword, string newPassword, string field)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await admin.Client.PostAsJsonAsync(
            ChangePasswordRoute, new { currentPassword, newPassword }, CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _), $"Expected an error for '{field}'.");
    }

    [Fact]
    public async Task ChangePassword_CannotBeUsedToGuessTheCurrentPassword()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await admin.Client.PostAsJsonAsync(
                ChangePasswordRoute, new { currentPassword = $"Wr0ngGuess{attempt}", newPassword = NewPassword }, CancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        using var correct = await admin.Client.PostAsJsonAsync(
            ChangePasswordRoute, new { currentPassword = TestAccounts.Password, newPassword = NewPassword }, CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
        Assert.Equal("account_locked", await ReadCodeAsync(correct));
    }

    [Fact]
    public async Task TemporaryPassword_AllowsOnlyChangingItUntilChanged()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var email = await CreateMemberAsync(admin, "Dispatcher");
        using var member = factory.CreateClient();

        using var login = await TestAccounts.LoginAsync(member, email, TemporaryPassword, CancellationToken);
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>(CancellationToken))!;
        Assert.True(token.MustChangePassword);
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        using var blocked = await member.GetAsync("/api/v1/secured-probe", CancellationToken);
        using var language = await member.PutAsJsonAsync("/api/v1/account/language", new { language = "ar" }, CancellationToken);
        using var profile = await member.GetAsync("/api/v1/auth/me", CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("password_change_required", await ReadCodeAsync(blocked));
        Assert.Equal(HttpStatusCode.Forbidden, language.StatusCode);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        await TestAccounts.ChangePasswordAsync(member, TemporaryPassword, NewPassword, CancellationToken);

        using var allowed = await member.GetAsync("/api/v1/secured-probe", CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
    }

    [Fact]
    public async Task TemporaryPassword_AlsoBlocksRoleProtectedEndpoints()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var secondAdminEmail = await CreateMemberAsync(admin, "TenantAdmin");
        using var secondAdmin = await TestAccounts.SignInAsync(factory, secondAdminEmail, TemporaryPassword, CancellationToken);

        using var response = await secondAdmin.GetAsync("/api/v1/users", CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("password_change_required", await ReadCodeAsync(response));
    }

    [Fact]
    public async Task PasswordReset_RequiresAPasswordChangeAgain()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var email = await CreateMemberAsync(admin, "Technician");
        using (var member = await TestAccounts.SignInAsync(factory, email, TemporaryPassword, CancellationToken))
        {
            await TestAccounts.ChangePasswordAsync(member, TemporaryPassword, NewPassword, CancellationToken);
        }

        var memberId = await FindMemberIdAsync(admin, email);
        using var reset = await admin.Client.PostAsJsonAsync(
            $"/api/v1/users/{memberId}/reset-password", new { temporaryPassword = "An0therTemp" }, CancellationToken);
        using var login = await TestAccounts.LoginAsync(admin.Client, email, "An0therTemp", CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.True((await login.Content.ReadFromJsonAsync<LoginResponse>(CancellationToken))!.MustChangePassword);
    }

    [Fact]
    public async Task ChangeLanguage_StoresTheSupportedLanguage()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var arabic = await admin.Client.PutAsJsonAsync("/api/v1/account/language", new { language = "ar" }, CancellationToken);
        using var french = await admin.Client.PutAsJsonAsync("/api/v1/account/language", new { language = "fr" }, CancellationToken);
        var profile = await admin.Client.GetFromJsonAsync<UserProfileResponse>("/api/v1/auth/me", CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, arabic.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, french.StatusCode);
        Assert.Equal("ar", profile!.PreferredLanguage);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    // HTTPS because the refresh token cookie is Secure; cookies are handled manually per session.
    private HttpClient CreateHttpsClient() => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false,
    });

    private static async Task<Session> SignInAsync(HttpClient client, string email, string password)
    {
        using var response = await TestAccounts.LoginAsync(client, email, password, CancellationToken);
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>(CancellationToken))!;
        var cookie = SetCookieHeaderValue.ParseList(response.Headers.GetValues(HeaderNames.SetCookie).ToList())
            .Single(value => value.Name == "refresh_token");
        return new Session(login.AccessToken, cookie.Value.ToString());
    }

    private static async Task<HttpResponseMessage> PostWithTokenAsync(HttpClient client, string route, string accessToken, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await client.SendAsync(request, CancellationToken);
    }

    private static async Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        request.Headers.Add(HeaderNames.Cookie, $"refresh_token={refreshToken}");
        return await client.SendAsync(request, CancellationToken);
    }

    private static string SessionIdOf(string accessToken) => new JsonWebToken(accessToken).GetClaim("sid").Value;

    private static async Task<string> CreateMemberAsync(SignedInUser admin, string role)
    {
        var email = $"member.{Guid.NewGuid():N}@example.com";
        using var response = await admin.Client.PostAsJsonAsync(
            "/api/v1/users", new { fullName = "Team Member", email, role, temporaryPassword = TemporaryPassword }, CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return email;
    }

    private static async Task<Guid> FindMemberIdAsync(SignedInUser admin, string email)
    {
        using var response = await admin.Client.GetAsync("/api/v1/users", CancellationToken);
        using var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        return page.RootElement.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("email").GetString() == email)
            .Select(item => item.GetProperty("id").GetGuid())
            .Single();
    }

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        return problem.RootElement.GetProperty("code").GetString();
    }

    private sealed record Session(string AccessToken, string RefreshToken);
}
