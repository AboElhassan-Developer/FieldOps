using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FieldOps.IntegrationTests.Identity;

public sealed class AuthenticationTests(FieldOpsApiFactory factory)
{
    private const string MeRoute = "/api/v1/auth/me";

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokenThatAuthorizesRequests()
    {
        using var client = factory.CreateClient();
        var (registration, account) = await TestAccounts.RegisterAsync(client, CancellationToken);

        using var response = await TestAccounts.LoginAsync(client, registration.Email, registration.Password, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(CancellationToken);
        Assert.NotNull(login);
        Assert.Equal("Bearer", login.TokenType);
        Assert.Equal(900, login.ExpiresIn);

        var token = new JsonWebToken(login.AccessToken);
        Assert.Equal(account.UserId.ToString(), token.Subject);
        Assert.Equal(account.TenantId.ToString(), token.GetClaim("tenant_id").Value);
        Assert.Equal(IdentityRoles.TenantAdmin, token.GetClaim("role").Value);
        Assert.Equal(TimeSpan.FromMinutes(15), token.ValidTo - token.IssuedAt);

        using var me = await GetMeAsync(client, login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var profile = await me.Content.ReadFromJsonAsync<UserProfileResponse>(CancellationToken);
        Assert.NotNull(profile);
        Assert.Equal(account.UserId, profile.UserId);
        Assert.Equal(account.TenantId, profile.TenantId);
        Assert.Equal(registration.Email, profile.Email);
        Assert.Equal([IdentityRoles.TenantAdmin], profile.Roles);
    }

    [Fact]
    public async Task Login_WithWrongPasswordOrUnknownEmail_ReturnsTheSameGenericError()
    {
        using var client = factory.CreateClient();
        var (registration, _) = await TestAccounts.RegisterAsync(client, CancellationToken);

        using var wrongPassword = await TestAccounts.LoginAsync(client, registration.Email, "Wr0ngPassword", CancellationToken);
        using var unknownEmail = await TestAccounts.LoginAsync(client, $"missing.{Guid.NewGuid():N}@example.com", TestAccounts.Password, CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        var (wrongPasswordCode, wrongPasswordDetail) = await ReadProblemAsync(wrongPassword);
        var (unknownEmailCode, unknownEmailDetail) = await ReadProblemAsync(unknownEmail);
        Assert.Equal("invalid_credentials", wrongPasswordCode);
        Assert.Equal(wrongPasswordCode, unknownEmailCode);
        Assert.Equal(wrongPasswordDetail, unknownEmailDetail);
    }

    [Fact]
    public async Task Login_AfterFiveFailedAttempts_LocksTheAccount()
    {
        using var client = factory.CreateClient();
        var (registration, _) = await TestAccounts.RegisterAsync(client, CancellationToken);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await TestAccounts.LoginAsync(client, registration.Email, "Wr0ngPassword", CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var correctPassword = await TestAccounts.LoginAsync(client, registration.Email, registration.Password, CancellationToken);
        using var wrongPassword = await TestAccounts.LoginAsync(client, registration.Email, "Wr0ngPassword", CancellationToken);

        // The lockout is revealed only to a caller who knows the password.
        Assert.Equal(HttpStatusCode.Unauthorized, correctPassword.StatusCode);
        Assert.Equal("account_locked", (await ReadProblemAsync(correctPassword)).Code);
        Assert.Equal("invalid_credentials", (await ReadProblemAsync(wrongPassword)).Code);
    }

    [Fact]
    public async Task Login_WhenUserIsDeactivated_IsForbidden()
    {
        using var client = factory.CreateClient();
        var (registration, account) = await TestAccounts.RegisterAsync(client, CancellationToken);
        await UpdateDatabaseAsync(db => db.Users
            .Where(user => user.Id == account.UserId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.IsActive, false), CancellationToken));

        using var response = await TestAccounts.LoginAsync(client, registration.Email, registration.Password, CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("user_deactivated", (await ReadProblemAsync(response)).Code);
    }

    [Fact]
    public async Task Login_WhenTenantIsSuspended_IsForbidden()
    {
        using var client = factory.CreateClient();
        var (registration, account) = await TestAccounts.RegisterAsync(client, CancellationToken);
        await UpdateDatabaseAsync(db => db.Tenants
            .Where(tenant => tenant.Id == account.TenantId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(tenant => tenant.Status, TenantStatus.Suspended), CancellationToken));

        using var response = await TestAccounts.LoginAsync(client, registration.Email, registration.Password, CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("tenant_suspended", (await ReadProblemAsync(response)).Code);
    }

    [Theory]
    [InlineData(MeRoute)]
    [InlineData("/api/v1/secured-probe")]
    [InlineData("/api/v1/does-not-exist")]
    public async Task ProtectedEndpointOrUnknownRoute_WithoutToken_ReturnsUnauthorizedProblem(string route)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(route, CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("unauthorized", (await ReadProblemAsync(response)).Code);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
    }

    [Fact]
    public async Task Me_WithExpiredToken_ReturnsUnauthorized()
    {
        var now = DateTime.UtcNow;
        var token = CreateToken(factory.JwtSigningKey, issuedAt: now.AddHours(-1), expires: now.AddMinutes(-10));
        using var client = factory.CreateClient();

        using var response = await GetMeAsync(client, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithTokenSignedByAnotherKey_ReturnsUnauthorized()
    {
        var now = DateTime.UtcNow;
        var foreignKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
        var token = CreateToken(foreignKey, issuedAt: now, expires: now.AddMinutes(15));
        using var client = factory.CreateClient();

        using var response = await GetMeAsync(client, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithTamperedToken_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient();
        var (registration, _) = await TestAccounts.RegisterAsync(client, CancellationToken);
        using var login = await TestAccounts.LoginAsync(client, registration.Email, registration.Password, CancellationToken);
        var accessToken = (await login.Content.ReadFromJsonAsync<LoginResponse>(CancellationToken))!.AccessToken;

        // Try to escalate privileges by editing the payload without re-signing it.
        var parts = accessToken.Split('.');
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1]))
            .Replace(IdentityRoles.TenantAdmin, IdentityRoles.PlatformAdmin, StringComparison.Ordinal);
        var tampered = $"{parts[0]}.{Base64UrlEncoder.Encode(payload)}.{parts[2]}";

        using var response = await GetMeAsync(client, tampered);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WhenRateLimitIsExceeded_ReturnsTooManyRequests()
    {
        await using var limitedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["RateLimiting:Login:PermitLimit"] = "2" })));
        using var client = limitedFactory.CreateClient();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var allowed = await client.PostAsJsonAsync("/api/v1/auth/login", new { }, CancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { }, CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("too_many_requests", (await ReadProblemAsync(response)).Code);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> GetMeAsync(HttpClient client, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, MeRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return SendAndDisposeRequestAsync(client, request);
    }

    private static async Task<HttpResponseMessage> SendAndDisposeRequestAsync(HttpClient client, HttpRequestMessage request)
    {
        using (request)
        {
            return await client.SendAsync(request, CancellationToken);
        }
    }

    private static string CreateToken(string signingKey, DateTime issuedAt, DateTime expires) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = FieldOpsApiFactory.JwtIssuer,
            Audience = FieldOpsApiFactory.JwtAudience,
            Subject = new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())]),
            IssuedAt = issuedAt,
            NotBefore = issuedAt,
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256),
        });

    private async Task UpdateDatabaseAsync(Func<IdentityModuleDbContext, Task<int>> update)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
        Assert.Equal(1, await update(dbContext));
    }

    private static async Task<(string? Code, string? Detail)> ReadProblemAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        var root = problem.RootElement;
        return (
            root.GetProperty("code").GetString(),
            root.TryGetProperty("detail", out var detail) ? detail.GetString() : null);
    }
}
