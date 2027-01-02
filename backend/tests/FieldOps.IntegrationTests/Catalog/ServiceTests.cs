using System.Net;
using System.Net.Http.Json;
using FieldOps.IntegrationTests.Customers;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Operations.Application;
using Microsoft.Data.SqlClient;

namespace FieldOps.IntegrationTests.Catalog;

public sealed class ServiceTests(FieldOpsApiFactory factory)
{
    private const string Route = CatalogApi.ServicesRoute;

    [Fact]
    public async Task Create_AsTenantAdmin_StoresDetailsWithTheCategoryName()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "تكييف");

        using var response = await CatalogApi.PostServiceAsync(admin.Client, new
        {
            categoryId = category.Id,
            name = "  تركيب تكييف سبليت  ",
            defaultPrice = 750.50m,
            estimatedDurationMinutes = 120,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await CustomerApi.ReadAsync<ServiceResponse>(response);
        Assert.Equal($"{Route}/{created.Id}", response.Headers.Location?.AbsolutePath);
        Assert.Equal(category.Id, created.CategoryId);
        Assert.Equal("تكييف", created.CategoryName);
        Assert.Equal("تركيب تكييف سبليت", created.Name);
        Assert.Equal(750.50m, created.DefaultPrice);
        Assert.Equal(120, created.EstimatedDurationMinutes);
        Assert.True(created.IsActive);
        Assert.Equal(created, await CatalogApi.GetServiceAsync(admin.Client, created.Id));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(10.50, 1440)]
    [InlineData(1234567.89, 30)]
    public async Task Create_AcceptsBoundaryValues(decimal defaultPrice, int estimatedDurationMinutes)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Inspection");

        var created = await CatalogApi.CreateServiceAsync(admin.Client, category.Id, "Site visit", defaultPrice, estimatedDurationMinutes);

        Assert.Equal(defaultPrice, created.DefaultPrice);
        Assert.Equal(estimatedDurationMinutes, created.EstimatedDurationMinutes);
    }

    [Theory]
    [InlineData("defaultPrice", -0.01, 60)]
    [InlineData("defaultPrice", 10.555, 60)]
    [InlineData("estimatedDurationMinutes", 100, 4)]
    [InlineData("estimatedDurationMinutes", 100, 1441)]
    public async Task Create_WithOutOfRangeValue_ReturnsFieldErrorInsteadOfRounding(
        string field, decimal defaultPrice, int estimatedDurationMinutes)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Inspection");

        using var response = await CatalogApi.PostServiceAsync(admin.Client, new
        {
            categoryId = category.Id,
            name = "Site visit",
            defaultPrice,
            estimatedDurationMinutes,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        var errors = problem.RootElement.GetProperty("errors");
        Assert.Equal([field], errors.EnumerateObject().Select(property => property.Name));
        Assert.Empty(await CatalogApi.ServiceNamesAsync(admin.Client));
    }

    [Fact]
    public async Task Create_WithMissingDetails_ReturnsFieldErrors()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await CatalogApi.PostServiceAsync(admin.Client, new { name = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        var errors = problem.RootElement.GetProperty("errors");
        foreach (var field in new[] { "categoryId", "name", "estimatedDurationMinutes" })
        {
            Assert.True(errors.TryGetProperty(field, out _), $"Expected an error for '{field}'.");
        }
    }

    [Fact]
    public async Task Create_InAnUnknownCategoryOrOneOfAnotherTenant_ReturnsCategoryFieldError()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var otherAdmin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var otherTenantsCategory = await CatalogApi.CreateCategoryAsync(otherAdmin.Client, "Plumbing");

        foreach (var categoryId in new[] { Guid.NewGuid(), otherTenantsCategory.Id })
        {
            using var response = await CatalogApi.PostServiceAsync(admin.Client, new
            {
                categoryId,
                name = "Leak repair",
                defaultPrice = 100m,
                estimatedDurationMinutes = 60,
            });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(response);
            Assert.Equal("service_category_not_found", problem.RootElement.GetProperty("code").GetString());
            Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("categoryId", out _));
        }

        Assert.Empty(await CatalogApi.ServiceNamesAsync(otherAdmin.Client));
    }

    [Fact]
    public async Task InactiveCategory_CannotReceiveNewMovedOrReactivatedServices()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var plumbing = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");
        var electrical = await CatalogApi.CreateCategoryAsync(admin.Client, "Electrical");
        var leakRepair = await CatalogApi.CreateServiceAsync(admin.Client, plumbing.Id, "Leak repair");
        var wiring = await CatalogApi.CreateServiceAsync(admin.Client, electrical.Id, "Wiring");
        using (await CatalogApi.ActAsync(admin.Client, Route, leakRepair.Id, "deactivate"))
        using (await CatalogApi.ActAsync(admin.Client, CatalogApi.CategoriesRoute, plumbing.Id, "deactivate"))
        {
        }

        using var create = await CatalogApi.PostServiceAsync(admin.Client, new
        {
            categoryId = plumbing.Id,
            name = "Drain cleaning",
            defaultPrice = 100m,
            estimatedDurationMinutes = 60,
        });
        using var move = await admin.Client.PutAsJsonAsync($"{Route}/{wiring.Id}", new
        {
            categoryId = plumbing.Id,
            name = wiring.Name,
            defaultPrice = wiring.DefaultPrice,
            estimatedDurationMinutes = wiring.EstimatedDurationMinutes,
            version = wiring.Version,
        }, CancellationToken);
        using var reactivate = await CatalogApi.ActAsync(admin.Client, Route, leakRepair.Id, "reactivate");

        foreach (var response in new[] { create, move, reactivate })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(response);
            Assert.Equal("service_category_inactive", problem.RootElement.GetProperty("code").GetString());
        }

        // An inactive service in the inactive category can still be corrected.
        var current = await CatalogApi.GetServiceAsync(admin.Client, leakRepair.Id);
        using var edit = await admin.Client.PutAsJsonAsync($"{Route}/{leakRepair.Id}", new
        {
            categoryId = plumbing.Id,
            name = "Leak repair",
            defaultPrice = 300m,
            estimatedDurationMinutes = 90,
            version = current.Version,
        }, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);

        Assert.Equal(electrical.Id, (await CatalogApi.GetServiceAsync(admin.Client, wiring.Id)).CategoryId);
        Assert.False((await CatalogApi.GetServiceAsync(admin.Client, leakRepair.Id)).IsActive);
    }

    [Fact]
    public async Task Names_AreUniquePerCategory_IgnoringSpellingAndCase()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var airConditioning = await CatalogApi.CreateCategoryAsync(admin.Client, "تكييف");
        var washers = await CatalogApi.CreateCategoryAsync(admin.Client, "غسالات");
        await CatalogApi.CreateServiceAsync(admin.Client, airConditioning.Id, "صيانة دورية");

        using var duplicate = await CatalogApi.PostServiceAsync(admin.Client, new
        {
            categoryId = airConditioning.Id,
            name = "صيانه  دوريه",
            defaultPrice = 100m,
            estimatedDurationMinutes = 60,
        });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(duplicate);
        Assert.Equal("service_name_taken", problem.RootElement.GetProperty("code").GetString());

        var sameNameElsewhere = await CatalogApi.CreateServiceAsync(admin.Client, washers.Id, "صيانة دورية");
        Assert.Equal("غسالات", sameNameElsewhere.CategoryName);
    }

    [Fact]
    public async Task Update_WithCurrentVersion_MovesAndReprices_AndWithStaleVersion_Conflicts()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var plumbing = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");
        var heating = await CatalogApi.CreateCategoryAsync(admin.Client, "Heating");
        var service = await CatalogApi.CreateServiceAsync(admin.Client, plumbing.Id, "Boiler check", 200m, 45);
        var path = $"{Route}/{service.Id}";

        using var update = await admin.Client.PutAsJsonAsync(path, new
        {
            categoryId = heating.Id,
            name = "Boiler inspection",
            defaultPrice = 275.25m,
            estimatedDurationMinutes = 60,
            version = service.Version,
        }, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await CustomerApi.ReadAsync<ServiceResponse>(update);
        Assert.Equal(heating.Id, updated.CategoryId);
        Assert.Equal("Heating", updated.CategoryName);
        Assert.Equal("Boiler inspection", updated.Name);
        Assert.Equal(275.25m, updated.DefaultPrice);
        Assert.Equal(60, updated.EstimatedDurationMinutes);
        Assert.NotNull(updated.ModifiedAt);

        using var stale = await admin.Client.PutAsJsonAsync(path, new
        {
            categoryId = plumbing.Id,
            name = "Overwritten",
            defaultPrice = 1m,
            estimatedDurationMinutes = 60,
            version = service.Version,
        }, CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(stale);
        Assert.Equal("concurrency_conflict", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(updated, await CatalogApi.GetServiceAsync(admin.Client, service.Id));
    }

    [Fact]
    public async Task Search_FiltersByCategoryAndStatus_AndListsNamesStartingWithTheTermFirst()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var plumbing = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");
        var electrical = await CatalogApi.CreateCategoryAsync(admin.Client, "Electrical");
        await CatalogApi.CreateServiceAsync(admin.Client, plumbing.Id, "Repair leaking pipe");
        await CatalogApi.CreateServiceAsync(admin.Client, plumbing.Id, "Pipe replacement");
        var retired = await CatalogApi.CreateServiceAsync(admin.Client, plumbing.Id, "Pipe inspection");
        await CatalogApi.CreateServiceAsync(admin.Client, electrical.Id, "Cable pipe fitting");
        using (await CatalogApi.ActAsync(admin.Client, Route, retired.Id, "deactivate"))
        {
        }

        // By name, "Cable pipe fitting" would come first; a name starting with the term comes first.
        Assert.Equal(
            ["Pipe replacement", "Cable pipe fitting", "Repair leaking pipe"],
            await CatalogApi.ServiceNamesAsync(admin.Client, "search=pipe&isActive=true"));
        Assert.Equal(
            ["Pipe inspection", "Pipe replacement", "Repair leaking pipe"],
            await CatalogApi.ServiceNamesAsync(admin.Client, $"categoryId={plumbing.Id}"));
        Assert.Equal(["Pipe inspection"], await CatalogApi.ServiceNamesAsync(admin.Client, "isActive=false"));
    }

    [Fact]
    public async Task Dispatcher_CanReadButNotChange_AndTechnicianCannotRead()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");
        var service = await CatalogApi.CreateServiceAsync(admin.Client, category.Id, "Leak repair");
        using var dispatcher = await TestAccounts.SignInNewMemberAsync(
            factory, admin.Client, IdentityRoles.Dispatcher, CancellationToken);
        using var technician = await TestAccounts.SignInNewMemberAsync(
            factory, admin.Client, IdentityRoles.Technician, CancellationToken);

        Assert.Equal(["Leak repair"], await CatalogApi.ServiceNamesAsync(dispatcher));
        Assert.Equal(service, await CatalogApi.GetServiceAsync(dispatcher, service.Id));

        using var create = await CatalogApi.PostServiceAsync(dispatcher, new
        {
            categoryId = category.Id,
            name = "Drain cleaning",
            defaultPrice = 100m,
            estimatedDurationMinutes = 60,
        });
        using var update = await dispatcher.PutAsJsonAsync($"{Route}/{service.Id}", new
        {
            categoryId = category.Id,
            name = "Free repair",
            defaultPrice = 0m,
            estimatedDurationMinutes = 60,
            version = service.Version,
        }, CancellationToken);
        using var deactivate = await CatalogApi.ActAsync(dispatcher, Route, service.Id, "deactivate");
        using var technicianList = await technician.GetAsync(Route, CancellationToken);

        foreach (var response in new[] { create, update, deactivate, technicianList })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(service, await CatalogApi.GetServiceAsync(admin.Client, service.Id));
    }

    [Fact]
    public async Task ServiceOfAnotherTenant_IsNotFoundAndUnchanged()
    {
        using var adminA = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var adminB = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var categoryOfA = await CatalogApi.CreateCategoryAsync(adminA.Client, "Plumbing");
        var serviceOfA = await CatalogApi.CreateServiceAsync(adminA.Client, categoryOfA.Id, "Leak repair");
        var categoryOfB = await CatalogApi.CreateCategoryAsync(adminB.Client, "Plumbing");
        var path = $"{Route}/{serviceOfA.Id}";

        using var get = await adminB.Client.GetAsync(path, CancellationToken);
        using var update = await adminB.Client.PutAsJsonAsync(path, new
        {
            categoryId = categoryOfB.Id,
            name = "Taken over",
            defaultPrice = 0m,
            estimatedDurationMinutes = 60,
            version = serviceOfA.Version,
        }, CancellationToken);
        using var deactivate = await CatalogApi.ActAsync(adminB.Client, Route, serviceOfA.Id, "deactivate");

        foreach (var response in new[] { get, update, deactivate })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(response);
            Assert.Equal("service_not_found", problem.RootElement.GetProperty("code").GetString());
        }

        Assert.Empty(await CatalogApi.ServiceNamesAsync(adminB.Client));
        Assert.Equal(serviceOfA, await CatalogApi.GetServiceAsync(adminA.Client, serviceOfA.Id));
    }

    [Fact]
    public async Task UnknownService_InArabic_IsNotFoundWithArabicMessage()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        admin.Client.DefaultRequestHeaders.Add("Accept-Language", "ar");

        using var response = await admin.Client.GetAsync($"{Route}/{Guid.NewGuid()}", CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal("الخدمة غير موجودة.", problem.RootElement.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("[DefaultPrice] = -1")]
    [InlineData("[EstimatedDurationMinutes] = 0")]
    [InlineData("[EstimatedDurationMinutes] = 1441")]
    public async Task Database_RejectsOutOfRangeValues(string assignment)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");
        var service = await CatalogApi.CreateServiceAsync(admin.Client, category.Id, "Leak repair");

        await using var connection = new SqlConnection(factory.GetConnectionString("FieldOps"));
        await connection.OpenAsync(CancellationToken);
        await using var command = new SqlCommand(
            $"UPDATE [operations].[Services] SET {assignment} WHERE [Id] = @id", connection);
        command.Parameters.AddWithValue("@id", service.Id);

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync(CancellationToken));

        // 547: the statement conflicted with a CHECK constraint.
        Assert.Equal(547, error.Number);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;
}
