using System.Net;
using System.Net.Http.Json;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Customers.Application;
using FieldOps.Modules.Customers.Domain;
using FieldOps.Modules.Identity.Contracts;
using Microsoft.Data.SqlClient;

namespace FieldOps.IntegrationTests.Customers;

public sealed class CustomerSiteTests(FieldOpsApiFactory factory)
{
    [Fact]
    public async Task Create_AsDispatcher_StoresTrimmedDetailsAndMakesTheFirstSiteTheDefault()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var dispatcher = await TestAccounts.SignInNewMemberAsync(
            factory, admin.Client, IdentityRoles.Dispatcher, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");

        using var response = await SiteApi.PostAsync(dispatcher, customer.Id, new
        {
            label = "  Home  ",
            addressLine = " 12 Nile Street, 3rd floor ",
            area = " Maadi ",
            city = " Cairo ",
            accessNotes = "   ",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await CustomerApi.ReadAsync<SiteResponse>(response);
        Assert.Equal(SiteApi.Route(customer.Id, created.Id), response.Headers.Location?.AbsolutePath);
        Assert.Equal(customer.Id, created.CustomerId);
        Assert.Equal("Home", created.Label);
        Assert.Equal("12 Nile Street, 3rd floor", created.AddressLine);
        Assert.Equal("Maadi", created.Area);
        Assert.Equal("Cairo", created.City);
        Assert.Null(created.AccessNotes);
        Assert.True(created.IsDefault);
        Assert.True(created.IsActive);
        Assert.False(string.IsNullOrEmpty(created.Version));

        var second = await SiteApi.CreateAsync(dispatcher, customer.Id, "Office");
        Assert.False(second.IsDefault);
        Assert.Equal(created, await SiteApi.GetAsync(admin.Client, customer.Id, created.Id));
    }

    [Fact]
    public async Task SetDefault_MovesTheDefaultInBothDirections()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        var home = await SiteApi.CreateAsync(admin.Client, customer.Id, "Home");
        var office = await SiteApi.CreateAsync(admin.Client, customer.Id, "Office");

        using (var response = await SiteApi.ActAsync(admin.Client, customer.Id, office.Id, "set-default"))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(["Office"], await SiteApi.DefaultLabelsAsync(admin.Client, customer.Id));

        using (var response = await SiteApi.ActAsync(admin.Client, customer.Id, home.Id, "set-default"))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(["Home"], await SiteApi.DefaultLabelsAsync(admin.Client, customer.Id));

        using (var response = await SiteApi.ActAsync(admin.Client, customer.Id, home.Id, "set-default"))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(["Home"], await SiteApi.DefaultLabelsAsync(admin.Client, customer.Id));
    }

    [Fact]
    public async Task Deactivate_ClearsTheDefault_AndReactivate_RestoresItWhenThereIsNone()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        var home = await SiteApi.CreateAsync(admin.Client, customer.Id, "Home");

        using (var response = await SiteApi.ActAsync(admin.Client, customer.Id, home.Id, "deactivate"))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        var inactive = await SiteApi.GetAsync(admin.Client, customer.Id, home.Id);
        Assert.False(inactive.IsActive);
        Assert.False(inactive.IsDefault);

        // A site added while no active site exists becomes the default.
        var office = await SiteApi.CreateAsync(admin.Client, customer.Id, "Office");
        Assert.True(office.IsDefault);

        // Reactivating keeps the current default.
        using (var response = await SiteApi.ActAsync(admin.Client, customer.Id, home.Id, "reactivate"))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(["Office"], await SiteApi.DefaultLabelsAsync(admin.Client, customer.Id));

        // Once no site is the default, reactivating one makes it the default.
        using (await SiteApi.ActAsync(admin.Client, customer.Id, office.Id, "deactivate"))
        using (await SiteApi.ActAsync(admin.Client, customer.Id, home.Id, "deactivate"))
        using (var response = await SiteApi.ActAsync(admin.Client, customer.Id, office.Id, "reactivate"))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(["Office"], await SiteApi.DefaultLabelsAsync(admin.Client, customer.Id));
    }

    [Fact]
    public async Task SetDefault_OnInactiveSite_IsRejected()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        await SiteApi.CreateAsync(admin.Client, customer.Id, "Home");
        var office = await SiteApi.CreateAsync(admin.Client, customer.Id, "Office");
        using (await SiteApi.ActAsync(admin.Client, customer.Id, office.Id, "deactivate"))
        {
        }

        using var response = await SiteApi.ActAsync(admin.Client, customer.Id, office.Id, "set-default");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal("site_inactive", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(["Home"], await SiteApi.DefaultLabelsAsync(admin.Client, customer.Id));
    }

    [Fact]
    public async Task Create_BeyondTheLimit_IsRejected()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        for (var number = 1; number <= Customer.MaxSites; number++)
        {
            await SiteApi.CreateAsync(admin.Client, customer.Id, $"Site {number}");
        }

        using var response = await SiteApi.PostAsync(admin.Client, customer.Id, new
        {
            label = "One more",
            addressLine = "12 Nile Street",
            area = "Maadi",
            city = "Cairo",
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal("site_limit_reached", problem.RootElement.GetProperty("code").GetString());
        Assert.Contains($"{Customer.MaxSites}", problem.RootElement.GetProperty("detail").GetString());
        Assert.Equal(Customer.MaxSites, (await SiteApi.ListAsync(admin.Client, customer.Id)).Count);
    }

    [Fact]
    public async Task Update_WithCurrentVersion_Succeeds_AndWithStaleVersion_Conflicts()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        var site = await SiteApi.CreateAsync(admin.Client, customer.Id, "Home");
        var path = SiteApi.Route(customer.Id, site.Id);

        using var update = await admin.Client.PutAsJsonAsync(path, new
        {
            label = "Villa",
            addressLine = "7 Palm Road",
            area = "Sheikh Zayed",
            city = "Giza",
            accessNotes = "Ring the side gate",
            version = site.Version,
        }, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await CustomerApi.ReadAsync<SiteResponse>(update);
        Assert.Equal("Villa", updated.Label);
        Assert.Equal("Ring the side gate", updated.AccessNotes);
        Assert.True(updated.IsDefault);
        Assert.NotNull(updated.ModifiedAt);
        Assert.NotEqual(site.Version, updated.Version);

        using var stale = await admin.Client.PutAsJsonAsync(path, new
        {
            label = "Overwritten",
            addressLine = "7 Palm Road",
            area = "Sheikh Zayed",
            city = "Giza",
            version = site.Version,
        }, CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(stale);
        Assert.Equal("concurrency_conflict", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(updated, await SiteApi.GetAsync(admin.Client, customer.Id, site.Id));
    }

    [Fact]
    public async Task Create_WithInvalidDetails_ReturnsFieldErrors()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");

        using var response = await SiteApi.PostAsync(admin.Client, customer.Id, new
        {
            label = " ",
            addressLine = "",
            area = new string('a', Site.AreaMaxLength + 1),
            accessNotes = new string('n', Site.AccessNotesMaxLength + 1),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal("validation_failed", problem.RootElement.GetProperty("code").GetString());
        var errors = problem.RootElement.GetProperty("errors");
        foreach (var field in new[] { "label", "addressLine", "area", "city", "accessNotes" })
        {
            Assert.True(errors.TryGetProperty(field, out _), $"Expected an error for '{field}'.");
        }

        Assert.Empty(await SiteApi.ListAsync(admin.Client, customer.Id));
    }

    [Fact]
    public async Task Update_WithInvalidVersion_ReturnsFieldError()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        var site = await SiteApi.CreateAsync(admin.Client, customer.Id, "Home");

        using var response = await admin.Client.PutAsJsonAsync(SiteApi.Route(customer.Id, site.Id), new
        {
            label = "Villa",
            addressLine = "7 Palm Road",
            area = "Sheikh Zayed",
            city = "Giza",
            version = "not-a-version",
        }, CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("version", out _));
    }

    [Fact]
    public async Task List_ShowsTheDefaultFirst_ThenActiveSites_ThenByName()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        await SiteApi.CreateAsync(admin.Client, customer.Id, "Warehouse");
        var archive = await SiteApi.CreateAsync(admin.Client, customer.Id, "Archive");
        await SiteApi.CreateAsync(admin.Client, customer.Id, "Office");
        var branch = await SiteApi.CreateAsync(admin.Client, customer.Id, "Branch");
        using (await SiteApi.ActAsync(admin.Client, customer.Id, archive.Id, "deactivate"))
        using (await SiteApi.ActAsync(admin.Client, customer.Id, branch.Id, "set-default"))
        {
        }

        var labels = (await SiteApi.ListAsync(admin.Client, customer.Id)).Select(site => site.Label);

        Assert.Equal(["Branch", "Office", "Warehouse", "Archive"], labels);
    }

    [Fact]
    public async Task Technician_CannotAccessSites()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        var site = await SiteApi.CreateAsync(admin.Client, customer.Id, "Home");
        using var technician = await TestAccounts.SignInNewMemberAsync(
            factory, admin.Client, IdentityRoles.Technician, CancellationToken);

        using var list = await technician.GetAsync(SiteApi.Route(customer.Id), CancellationToken);
        using var get = await technician.GetAsync(SiteApi.Route(customer.Id, site.Id), CancellationToken);
        using var create = await SiteApi.PostAsync(technician, customer.Id, new { label = "X", addressLine = "X", area = "X", city = "X" });

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, get.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task SitesOfAnotherTenantsCustomer_AreNotFoundAndUnchanged()
    {
        using var adminA = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var adminB = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customerOfA = await CustomerApi.CreateAsync(adminA.Client, "Sara Ali", "01001234567");
        var siteOfA = await SiteApi.CreateAsync(adminA.Client, customerOfA.Id, "Home");
        var path = SiteApi.Route(customerOfA.Id, siteOfA.Id);

        using var list = await adminB.Client.GetAsync(SiteApi.Route(customerOfA.Id), CancellationToken);
        using var get = await adminB.Client.GetAsync(path, CancellationToken);
        using var create = await SiteApi.PostAsync(adminB.Client, customerOfA.Id, new { label = "X", addressLine = "X", area = "X", city = "X" });
        using var update = await adminB.Client.PutAsJsonAsync(
            path, new { label = "Taken over", addressLine = "X", area = "X", city = "X", version = siteOfA.Version }, CancellationToken);
        using var deactivate = await SiteApi.ActAsync(adminB.Client, customerOfA.Id, siteOfA.Id, "deactivate");

        foreach (var response in new[] { list, get, create, update, deactivate })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(response);
            Assert.Equal("customer_not_found", problem.RootElement.GetProperty("code").GetString());
        }

        Assert.Equal([siteOfA], await SiteApi.ListAsync(adminA.Client, customerOfA.Id));
    }

    [Fact]
    public async Task SiteUnderAnotherCustomer_IsNotFound()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var sara = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        var omar = await CustomerApi.CreateAsync(admin.Client, "Omar Adel", "01007654321");
        var sarasSite = await SiteApi.CreateAsync(admin.Client, sara.Id, "Home");

        using var get = await admin.Client.GetAsync(SiteApi.Route(omar.Id, sarasSite.Id), CancellationToken);
        using var setDefault = await SiteApi.ActAsync(admin.Client, omar.Id, sarasSite.Id, "set-default");

        foreach (var response in new[] { get, setDefault })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(response);
            Assert.Equal("site_not_found", problem.RootElement.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task UnknownSite_InArabic_IsNotFoundWithArabicMessage()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        admin.Client.DefaultRequestHeaders.Add("Accept-Language", "ar");

        using var response = await admin.Client.GetAsync(SiteApi.Route(customer.Id, Guid.NewGuid()), CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal("site_not_found", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("الموقع غير موجود.", problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Database_RejectsASecondDefaultSite()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var customer = await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");
        await SiteApi.CreateAsync(admin.Client, customer.Id, "Home");
        var office = await SiteApi.CreateAsync(admin.Client, customer.Id, "Office");

        await using var connection = new SqlConnection(factory.GetConnectionString("FieldOps"));
        await connection.OpenAsync(CancellationToken);
        await using var command = new SqlCommand(
            "UPDATE [customers].[Sites] SET [IsDefault] = 1 WHERE [Id] = @id", connection);
        command.Parameters.AddWithValue("@id", office.Id);

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync(CancellationToken));

        Assert.Equal(2601, error.Number);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;
}
