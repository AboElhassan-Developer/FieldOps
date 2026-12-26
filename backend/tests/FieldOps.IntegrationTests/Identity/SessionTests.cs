using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace FieldOps.IntegrationTests.Identity;

public sealed class SessionTests(FieldOpsApiFactory factory)
{
    private const string CookieName = "refresh_token";
    private const string RefreshRoute = "/api/v1/auth/refresh";
    private const string LogoutRoute = "/api/v1/auth/logout";

    [Fact]
    public async Task Login_SetsAProtectedRefreshTokenCookie()
    {
        using var client = CreateClient();
        var (registration, _) = await TestAccounts.RegisterAsync(client, CancellationToken);

        using var response = await TestAccounts.LoginAsync(client, registration.Email, registration.Password, CancellationToken);

        var cookie = GetRefreshCookie(response);
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
        Assert.Equal("/api/v1/auth", cookie.Path.ToString());
        Assert.NotNull(cookie.Expires);
        Assert.InRange(cookie.Expires.Value, DateTimeOffset.UtcNow.AddDays(7).AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(7).AddMinutes(5));
    }

    [Fact]
    public async Task Refresh_WithValidCookie_ReturnsWorkingAccessTokenAndRotatesTheCookie()
    {
        using var client = CreateClient();
        var session = await SignInAsync(client);

        using var response = await RefreshAsync(client, session.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var newRefreshToken = GetRefreshCookie(response).Value.ToString();
        Assert.NotEqual(session.RefreshToken, newRefreshToken);

        var accessToken = (await response.Content.ReadFromJsonAsync<LoginResponse>(CancellationToken))!.AccessToken;
        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var meResponse = await client.SendAsync(me, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithAnAlreadyRotatedToken_RevokesTheWholeSession()
    {
        using var client = CreateClient();
        var session = await SignInAsync(client);
        using var firstRefresh = await RefreshAsync(client, session.RefreshToken);
        var rotatedToken = GetRefreshCookie(firstRefresh).Value.ToString();

        // The old token is presented again, as an attacker holding a stolen copy would.
        using var reuse = await RefreshAsync(client, session.RefreshToken);
        using var afterReuse = await RefreshAsync(client, rotatedToken);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal("invalid_refresh_token", await ReadCodeAsync(reuse));
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Refresh_ConcurrentRequestsWithTheSameToken_OnlyOneSucceeds()
    {
        using var client = CreateClient();
        var session = await SignInAsync(client);

        var responses = await Task.WhenAll(
            RefreshAsync(client, session.RefreshToken),
            RefreshAsync(client, session.RefreshToken));

        try
        {
            var statusCodes = responses.Select(response => response.StatusCode).Order().ToArray();
            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Unauthorized], statusCodes);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task Refresh_WithExpiredToken_ReturnsUnauthorized()
    {
        using var client = CreateClient();
        var session = await SignInAsync(client);
        await UpdateTokensAsync(session.UserId, tokens => tokens.ExecuteUpdateAsync(
            setters => setters.SetProperty(token => token.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)),
            CancellationToken));

        using var response = await RefreshAsync(client, session.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_refresh_token", await ReadCodeAsync(response));
    }

    [Fact]
    public async Task Refresh_NeverExtendsTheTokenBeyondTheSessionLifetime()
    {
        using var client = CreateClient();
        var session = await SignInAsync(client);
        var sessionEnd = DateTimeOffset.UtcNow.AddHours(1);
        await UpdateTokensAsync(session.UserId, tokens => tokens.ExecuteUpdateAsync(
            setters => setters.SetProperty(token => token.SessionExpiresAt, sessionEnd),
            CancellationToken));

        using var response = await RefreshAsync(client, session.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookieExpires = GetRefreshCookie(response).Expires;
        Assert.NotNull(cookieExpires);
        Assert.InRange(cookieExpires.Value, sessionEnd.AddSeconds(-1), sessionEnd.AddSeconds(1));
    }

    [Fact]
    public async Task Refresh_AfterTheTenantIsSuspended_IsForbiddenAndClearsTheCookie()
    {
        using var client = CreateClient();
        var session = await SignInAsync(client);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>().Tenants
                .Where(tenant => tenant.Id == session.TenantId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(tenant => tenant.Status, TenantStatus.Suspended), CancellationToken);
        }

        using var response = await RefreshAsync(client, session.RefreshToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("tenant_suspended", await ReadCodeAsync(response));
        AssertCookieDeleted(response);
    }

    [Fact]
    public async Task Refresh_WithoutCookie_ReturnsUnauthorized()
    {
        using var client = CreateClient();

        using var response = await client.PostAsync(RefreshRoute, content: null, CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_refresh_token", await ReadCodeAsync(response));
    }

    [Fact]
    public async Task Logout_RevokesTheSessionAndClearsTheCookie()
    {
        using var client = CreateClient();
        var session = await SignInAsync(client);

        using var logout = await SendWithCookieAsync(client, LogoutRoute, session.RefreshToken);
        using var refreshAfterLogout = await RefreshAsync(client, session.RefreshToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        AssertCookieDeleted(logout);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogout.StatusCode);
    }

    [Fact]
    public async Task RefreshTokens_AreStoredOnlyAsHashes()
    {
        using var client = CreateClient();
        var session = await SignInAsync(client);

        await using var scope = factory.Services.CreateAsyncScope();
        var storedHashes = await scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>().RefreshTokens
            .Where(token => token.UserId == session.UserId)
            .Select(token => token.TokenHash)
            .ToListAsync(CancellationToken);

        var expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(session.RefreshToken)));
        Assert.Equal([expectedHash], storedHashes);
        Assert.DoesNotContain(session.RefreshToken, storedHashes);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    // HTTPS because the cookie is Secure; cookies are handled manually so tests can replay old values.
    private HttpClient CreateClient() => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false,
    });

    private static async Task<SignedInSession> SignInAsync(HttpClient client)
    {
        var (registration, account) = await TestAccounts.RegisterAsync(client, CancellationToken);
        using var response = await TestAccounts.LoginAsync(client, registration.Email, registration.Password, CancellationToken);
        response.EnsureSuccessStatusCode();
        return new SignedInSession(account.UserId, account.TenantId, GetRefreshCookie(response).Value.ToString());
    }

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken) =>
        SendWithCookieAsync(client, RefreshRoute, refreshToken);

    private static async Task<HttpResponseMessage> SendWithCookieAsync(HttpClient client, string route, string refreshToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route);
        request.Headers.Add(HeaderNames.Cookie, $"{CookieName}={refreshToken}");
        return await client.SendAsync(request, CancellationToken);
    }

    private static SetCookieHeaderValue GetRefreshCookie(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues(HeaderNames.SetCookie, out var values), "Expected a Set-Cookie header.");
        return Assert.Single(SetCookieHeaderValue.ParseList(values.ToList()), cookie => cookie.Name == CookieName);
    }

    private static void AssertCookieDeleted(HttpResponseMessage response)
    {
        var cookie = GetRefreshCookie(response);
        Assert.True(cookie.Expires < DateTimeOffset.UtcNow, "Expected the refresh token cookie to be expired.");
        Assert.Equal("/api/v1/auth", cookie.Path.ToString());
    }

    private async Task UpdateTokensAsync(Guid userId, Func<IQueryable<RefreshToken>, Task<int>> update)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>().RefreshTokens
            .Where(token => token.UserId == userId);
        Assert.Equal(1, await update(tokens));
    }

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        return problem.RootElement.GetProperty("code").GetString();
    }

    private sealed record SignedInSession(Guid UserId, Guid TenantId, string RefreshToken);
}
