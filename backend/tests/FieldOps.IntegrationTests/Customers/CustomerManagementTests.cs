using System.Net;
using System.Net.Http.Json;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Customers.Application;
using FieldOps.Modules.Customers.Domain;
using FieldOps.Modules.Identity.Contracts;

namespace FieldOps.IntegrationTests.Customers;

public sealed class CustomerManagementTests(FieldOpsApiFactory factory)
{
    private const string Route = CustomerApi.Route;

    [Fact]
    public async Task Create_AsDispatcher_StoresTrimmedDetailsAndNormalizedPhones()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var dispatcher = await TestAccounts.SignInNewMemberAsync(
            factory, admin.Client, IdentityRoles.Dispatcher, CancellationToken);

        using var response = await CustomerApi.PostAsync(dispatcher, new
        {
            type = "Business",
            name = "  شركة النور  ",
            primaryPhone = "0100 123 4567",
            secondaryPhone = " ",
            email = " info@alnoor.example ",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await CustomerApi.ReadAsync<CustomerResponse>(response);
        Assert.Equal($"{Route}/{created.Id}", response.Headers.Location?.AbsolutePath);
        Assert.Equal(CustomerType.Business, created.Type);
        Assert.Equal("شركة النور", created.Name);
        Assert.Equal("01001234567", created.PrimaryPhone);
        Assert.Null(created.SecondaryPhone);
        Assert.Equal("info@alnoor.example", created.Email);
        Assert.True(created.IsActive);
        Assert.False(string.IsNullOrEmpty(created.Version));
        Assert.Null(created.ModifiedAt);

        Assert.Equal(created, await CustomerApi.GetAsync(admin.Client, created.Id));
    }

    [Fact]
    public async Task Technician_CannotAccessCustomers()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        using var technician = await TestAccounts.SignInNewMemberAsync(
            factory, admin.Client, IdentityRoles.Technician, CancellationToken);

        using var list = await technician.GetAsync(Route, CancellationToken);
        using var get = await technician.GetAsync($"{Route}/{customer.Id}", CancellationToken);
        using var create = await CustomerApi.PostAsync(technician, new { type = "Individual", name = "X", primaryPhone = "01001234567" });

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, get.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Create_WithInvalidDetails_ReturnsFieldErrors()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await CustomerApi.PostAsync(admin.Client, new
        {
            type = "Individual",
            name = "",
            primaryPhone = "call me",
            secondaryPhone = "12",
            email = "not-an-email",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal("validation_failed", problem.RootElement.GetProperty("code").GetString());
        var errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.True(errors.TryGetProperty("primaryPhone", out _));
        Assert.True(errors.TryGetProperty("secondaryPhone", out _));
        Assert.True(errors.TryGetProperty("email", out _));
    }

    [Fact]
    public async Task Update_WithCurrentVersion_SavesDetailsAndReturnsANewVersion()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");

        using var response = await admin.Client.PutAsJsonAsync(
            $"{Route}/{customer.Id}",
            new { type = "Business", name = "Sara Ali Trading", primaryPhone = "+20 122 555 0000", secondaryPhone = "0100 123 4567", email = "sara@example.com", version = customer.Version },
            CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await CustomerApi.ReadAsync<CustomerResponse>(response);
        Assert.Equal("Sara Ali Trading", updated.Name);
        Assert.Equal(CustomerType.Business, updated.Type);
        Assert.Equal("+201225550000", updated.PrimaryPhone);
        Assert.Equal("01001234567", updated.SecondaryPhone);
        Assert.Equal("sara@example.com", updated.Email);
        Assert.NotEqual(customer.Version, updated.Version);
        Assert.NotNull(updated.ModifiedAt);
        Assert.Equal(updated, await CustomerApi.GetAsync(admin.Client, customer.Id));
    }

    [Fact]
    public async Task Update_WithAnOlderVersion_IsAConflictAndKeepsTheNewerChange()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");

        // Two dispatchers opened the same customer; the first one saves.
        using var first = await admin.Client.PutAsJsonAsync(
            $"{Route}/{customer.Id}",
            new { type = "Individual", name = "Sara Ali Hassan", primaryPhone = "01001234567", version = customer.Version },
            CancellationToken);
        first.EnsureSuccessStatusCode();

        using var second = await admin.Client.PutAsJsonAsync(
            $"{Route}/{customer.Id}",
            new { type = "Individual", name = "Sara A.", primaryPhone = "01001234567", version = customer.Version },
            CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(second);
        Assert.Equal("concurrency_conflict", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("Sara Ali Hassan", (await CustomerApi.GetAsync(admin.Client, customer.Id)).Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-version")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==")]
    public async Task Update_WithoutAValidVersion_ReturnsAFieldError(string? version)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");

        using var response = await admin.Client.PutAsJsonAsync(
            $"{Route}/{customer.Id}",
            new { type = "Individual", name = "Sara", primaryPhone = "01001234567", version },
            CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("version", out _));
    }

    [Fact]
    public async Task DeactivateAndReactivate_AreRepeatable()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");

        foreach (var _ in Enumerable.Range(0, 2))
        {
            using var deactivated = await admin.Client.PostAsync($"{Route}/{customer.Id}/deactivate", null, CancellationToken);
            Assert.Equal(HttpStatusCode.NoContent, deactivated.StatusCode);
        }

        Assert.False((await CustomerApi.GetAsync(admin.Client, customer.Id)).IsActive);

        foreach (var _ in Enumerable.Range(0, 2))
        {
            using var reactivated = await admin.Client.PostAsync($"{Route}/{customer.Id}/reactivate", null, CancellationToken);
            Assert.Equal(HttpStatusCode.NoContent, reactivated.StatusCode);
        }

        Assert.True((await CustomerApi.GetAsync(admin.Client, customer.Id)).IsActive);
    }

    [Fact]
    public async Task CustomerOfAnotherTenant_IsNotFoundAndUnchanged()
    {
        using var adminA = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var adminB = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customerOfA = await CustomerApi.CreateAsync(adminA.Client, "Sara Ali", "01001234567");
        var path = $"{Route}/{customerOfA.Id}";

        using var get = await adminB.Client.GetAsync(path, CancellationToken);
        using var update = await adminB.Client.PutAsJsonAsync(
            path, new { type = "Individual", name = "Taken over", primaryPhone = "01001234567", version = customerOfA.Version }, CancellationToken);
        using var deactivate = await adminB.Client.PostAsync($"{path}/deactivate", null, CancellationToken);
        using var reactivate = await adminB.Client.PostAsync($"{path}/reactivate", null, CancellationToken);

        foreach (var response in new[] { get, update, deactivate, reactivate })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(response);
            Assert.Equal("customer_not_found", problem.RootElement.GetProperty("code").GetString());
        }

        Assert.Empty(await CustomerApi.SearchNamesAsync(adminB.Client, "search=Sara"));
        Assert.Equal(customerOfA, await CustomerApi.GetAsync(adminA.Client, customerOfA.Id));
    }

    [Fact]
    public async Task UnknownCustomer_InArabic_IsNotFoundWithArabicMessage()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        admin.Client.DefaultRequestHeaders.Add("Accept-Language", "ar");

        using var response = await admin.Client.GetAsync($"{Route}/{Guid.NewGuid()}", CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal("customer_not_found", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("العميل غير موجود.", problem.RootElement.GetProperty("detail").GetString());
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;
}
