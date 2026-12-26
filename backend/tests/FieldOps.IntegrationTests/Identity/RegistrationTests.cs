using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity.Application.Registration;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FieldOps.IntegrationTests.Identity;

public sealed class RegistrationTests(FieldOpsApiFactory factory)
{
    private const string RegisterRoute = "/api/v1/auth/register";

    [Fact]
    public async Task Register_WithValidRequest_CreatesTenantAndTenantAdmin()
    {
        var request = TestAccounts.NewRegistration();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(RegisterRoute, request, CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<RegisterTenantResponse>(CancellationToken);
        Assert.NotNull(body);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        var tenant = await dbContext.Tenants.SingleAsync(t => t.Id == body.TenantId, CancellationToken);
        Assert.Equal(request.CompanyName, tenant.Name);
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Equal(request.TimeZone, tenant.TimeZone);
        Assert.Equal(request.Currency, tenant.Currency);
        Assert.Equal(0m, tenant.TaxRate);
        Assert.Equal(Tenant.DefaultInvoicePrefix, tenant.InvoicePrefix);

        var user = await userManager.FindByIdAsync(body.UserId.ToString());
        Assert.NotNull(user);
        Assert.Equal(tenant.Id, user.TenantId);
        Assert.Equal(request.Email, user.Email);
        Assert.True(user.IsActive);
        Assert.True(await userManager.IsInRoleAsync(user, IdentityRoles.TenantAdmin));
        Assert.NotEqual(request.Password, user.PasswordHash);
        Assert.True(await userManager.CheckPasswordAsync(user, request.Password));
    }

    [Fact]
    public async Task Register_WithEmailAlreadyRegisteredInDifferentCase_ReturnsConflictAndStoresNothing()
    {
        var first = TestAccounts.NewRegistration();
        var second = TestAccounts.NewRegistration() with { Email = first.Email.ToUpperInvariant() };
        using var client = factory.CreateClient();
        using var firstResponse = await client.PostAsJsonAsync(RegisterRoute, first, CancellationToken);
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

        using var response = await client.PostAsJsonAsync(RegisterRoute, second, CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("email_already_registered", await ReadCodeAsync(response));
        Assert.Equal(0, await CountTenantsAsync(second.CompanyName));
    }

    [Fact]
    public async Task Register_WithWeakPassword_ReturnsPasswordErrorsAndStoresNothing()
    {
        var request = TestAccounts.NewRegistration() with { Password = "password" };
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(RegisterRoute, request, CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ReadJsonAsync(response);
        Assert.Equal("validation_failed", problem.RootElement.GetProperty("code").GetString());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("password", out _));

        // The tenant row was inserted before the password was rejected; the rollback must remove it.
        Assert.Equal(0, await CountTenantsAsync(request.CompanyName));
    }

    [Fact]
    public async Task Register_WithMissingAndInvalidFields_ReturnsFieldErrors()
    {
        var request = new
        {
            fullName = "Owner",
            email = "not-an-email",
            password = TestAccounts.Password,
            timeZone = "Egypt Standard Time",
            currency = "XYZ",
            defaultLanguage = "fr",
        };
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(RegisterRoute, request, CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ReadJsonAsync(response);
        var errors = problem.RootElement.GetProperty("errors");
        string[] expectedFields = ["companyName", "email", "timeZone", "currency", "defaultLanguage"];
        Assert.All(expectedFields, field => Assert.True(errors.TryGetProperty(field, out _), $"Missing error for '{field}'."));
    }

    [Fact]
    public async Task Register_ConcurrentRequestsWithSameEmail_CreatesOnlyOneAccount()
    {
        var first = TestAccounts.NewRegistration();
        var second = TestAccounts.NewRegistration() with { Email = first.Email };
        using var client = factory.CreateClient();

        var responses = await Task.WhenAll(
            client.PostAsJsonAsync(RegisterRoute, first, CancellationToken),
            client.PostAsJsonAsync(RegisterRoute, second, CancellationToken));

        try
        {
            var statusCodes = responses.Select(r => r.StatusCode).Order().ToArray();
            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], statusCodes);
            Assert.Equal(1, await CountTenantsAsync(first.CompanyName) + await CountTenantsAsync(second.CompanyName));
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
    public async Task Register_WhenRateLimitIsExceeded_ReturnsTooManyRequests()
    {
        await using var limitedFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["RateLimiting:Registration:PermitLimit"] = "2" })));
        using var client = limitedFactory.CreateClient();

        // The limiter runs before validation, so invalid requests use up the limit without creating data.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var allowed = await client.PostAsJsonAsync(RegisterRoute, new { }, CancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        using var response = await client.PostAsJsonAsync(RegisterRoute, new { }, CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("too_many_requests", await ReadCodeAsync(response));
        Assert.True(response.Headers.RetryAfter is not null, "Expected a Retry-After header.");
    }

    [Fact]
    public async Task Register_WhenRegistrationIsDisabled_RespondsAsIfTheEndpointDidNotExist()
    {
        await using var demoHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Registration:Enabled"] = "false" })));
        using var client = demoHost.CreateClient();
        var request = TestAccounts.NewRegistration();

        using var valid = await client.PostAsJsonAsync(RegisterRoute, request, CancellationToken);
        using var invalid = await client.PostAsJsonAsync(RegisterRoute, new { }, CancellationToken);

        // Not found even for an invalid body: validation errors would reveal the endpoint.
        Assert.Equal(HttpStatusCode.NotFound, valid.StatusCode);
        Assert.Equal("not_found", await ReadCodeAsync(valid));
        Assert.Equal(HttpStatusCode.NotFound, invalid.StatusCode);
        Assert.Equal(0, await CountTenantsAsync(request.CompanyName));
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private async Task<int> CountTenantsAsync(string companyName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
        return await dbContext.Tenants.CountAsync(t => t.Name == companyName, CancellationToken);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var problem = await ReadJsonAsync(response);
        return problem.RootElement.GetProperty("code").GetString();
    }
}
