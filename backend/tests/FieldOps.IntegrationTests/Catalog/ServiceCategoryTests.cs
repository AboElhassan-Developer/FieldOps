using System.Net;
using System.Net.Http.Json;
using FieldOps.IntegrationTests.Customers;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Operations.Application;
using Microsoft.Data.SqlClient;

namespace FieldOps.IntegrationTests.Catalog;

public sealed class ServiceCategoryTests(FieldOpsApiFactory factory)
{
    private const string Route = CatalogApi.CategoriesRoute;

    [Fact]
    public async Task Create_AsTenantAdmin_StoresTrimmedName()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await CatalogApi.PostCategoryAsync(admin.Client, new { name = "  تكييف  " });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await CustomerApi.ReadAsync<ServiceCategoryResponse>(response);
        Assert.Equal($"{Route}/{created.Id}", response.Headers.Location?.AbsolutePath);
        Assert.Equal("تكييف", created.Name);
        Assert.True(created.IsActive);
        Assert.False(string.IsNullOrEmpty(created.Version));
        Assert.Equal(created, await CatalogApi.GetCategoryAsync(admin.Client, created.Id));
    }

    [Theory]
    [InlineData("صيانة عامة", "صيانه  عامه")]
    [InlineData("Plumbing", " PLUMBING ")]
    [InlineData("أجهزة", "اجهزه")]
    public async Task Create_WithNameDifferingOnlyInSpellingOrCase_IsRejected(string existing, string duplicate)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CatalogApi.CreateCategoryAsync(admin.Client, existing);

        using var response = await CatalogApi.PostCategoryAsync(admin.Client, new { name = duplicate });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal("service_category_name_taken", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal([existing], await CatalogApi.CategoryNamesAsync(admin.Client));
    }

    [Fact]
    public async Task Create_WithTheNameOfAnInactiveCategory_IsRejected()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");
        using (await CatalogApi.ActAsync(admin.Client, Route, category.Id, "deactivate"))
        {
        }

        using var response = await CatalogApi.PostCategoryAsync(admin.Client, new { name = "Plumbing" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task SameName_InAnotherCompany_IsAllowed()
    {
        using var adminA = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var adminB = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CatalogApi.CreateCategoryAsync(adminA.Client, "Plumbing");

        using var response = await CatalogApi.PostCategoryAsync(adminB.Client, new { name = "Plumbing" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Rename_WithCurrentVersion_Succeeds_AndToATakenNameOrWithStaleVersion_Conflicts()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CatalogApi.CreateCategoryAsync(admin.Client, "Electrical");
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbng");
        var path = $"{Route}/{category.Id}";

        using var renamed = await admin.Client.PutAsJsonAsync(path, new { name = "Plumbing", version = category.Version }, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var updated = await CustomerApi.ReadAsync<ServiceCategoryResponse>(renamed);
        Assert.Equal("Plumbing", updated.Name);
        Assert.NotNull(updated.ModifiedAt);

        using var taken = await admin.Client.PutAsJsonAsync(path, new { name = "electrical", version = updated.Version }, CancellationToken);
        using var takenProblem = await CustomerApi.ReadProblemAsync(taken);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("service_category_name_taken", takenProblem.RootElement.GetProperty("code").GetString());

        using var stale = await admin.Client.PutAsJsonAsync(path, new { name = "Water", version = category.Version }, CancellationToken);
        using var staleProblem = await CustomerApi.ReadProblemAsync(stale);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("concurrency_conflict", staleProblem.RootElement.GetProperty("code").GetString());

        Assert.Equal(updated, await CatalogApi.GetCategoryAsync(admin.Client, category.Id));
    }

    [Fact]
    public async Task Deactivate_IsRejectedWhileTheCategoryHasActiveServices()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");
        var service = await CatalogApi.CreateServiceAsync(admin.Client, category.Id, "Leak repair");

        using (var rejected = await CatalogApi.ActAsync(admin.Client, Route, category.Id, "deactivate"))
        {
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(rejected);
            Assert.Equal("service_category_has_active_services", problem.RootElement.GetProperty("code").GetString());
        }

        Assert.True((await CatalogApi.GetCategoryAsync(admin.Client, category.Id)).IsActive);

        using (await CatalogApi.ActAsync(admin.Client, CatalogApi.ServicesRoute, service.Id, "deactivate"))
        using (var deactivated = await CatalogApi.ActAsync(admin.Client, Route, category.Id, "deactivate"))
        {
            Assert.Equal(HttpStatusCode.NoContent, deactivated.StatusCode);
        }

        Assert.False((await CatalogApi.GetCategoryAsync(admin.Client, category.Id)).IsActive);

        using (var reactivated = await CatalogApi.ActAsync(admin.Client, Route, category.Id, "reactivate"))
        {
            Assert.Equal(HttpStatusCode.NoContent, reactivated.StatusCode);
        }

        Assert.True((await CatalogApi.GetCategoryAsync(admin.Client, category.Id)).IsActive);
    }

    [Fact]
    public async Task Search_ListsNamesStartingWithTheTermFirst_AndFiltersByStatus()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CatalogApi.CreateCategoryAsync(admin.Client, "Heating");
        await CatalogApi.CreateCategoryAsync(admin.Client, "Air conditioning");
        await CatalogApi.CreateCategoryAsync(admin.Client, "Central heating");
        var archived = await CatalogApi.CreateCategoryAsync(admin.Client, "Boilers");
        using (await CatalogApi.ActAsync(admin.Client, Route, archived.Id, "deactivate"))
        {
        }

        // By name, "Central heating" would come before "Heating"; a name starting with the term comes first.
        Assert.Equal(["Air conditioning", "Boilers", "Central heating", "Heating"], await CatalogApi.CategoryNamesAsync(admin.Client));
        Assert.Equal(["Heating", "Central heating"], await CatalogApi.CategoryNamesAsync(admin.Client, "search=HEAT&isActive=true"));
        Assert.Equal(["Boilers"], await CatalogApi.CategoryNamesAsync(admin.Client, "isActive=false"));
    }

    [Fact]
    public async Task Dispatcher_CanReadButNotChange_AndTechnicianCannotRead()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");
        using var dispatcher = await TestAccounts.SignInNewMemberAsync(
            factory, admin.Client, IdentityRoles.Dispatcher, CancellationToken);
        using var technician = await TestAccounts.SignInNewMemberAsync(
            factory, admin.Client, IdentityRoles.Technician, CancellationToken);

        Assert.Equal(["Plumbing"], await CatalogApi.CategoryNamesAsync(dispatcher));
        Assert.Equal(category, await CatalogApi.GetCategoryAsync(dispatcher, category.Id));

        using var create = await CatalogApi.PostCategoryAsync(dispatcher, new { name = "Electrical" });
        using var update = await dispatcher.PutAsJsonAsync(
            $"{Route}/{category.Id}", new { name = "Renamed", version = category.Version }, CancellationToken);
        using var deactivate = await CatalogApi.ActAsync(dispatcher, Route, category.Id, "deactivate");
        using var reactivate = await CatalogApi.ActAsync(dispatcher, Route, category.Id, "reactivate");
        using var technicianList = await technician.GetAsync(Route, CancellationToken);

        foreach (var response in new[] { create, update, deactivate, reactivate, technicianList })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(category, await CatalogApi.GetCategoryAsync(admin.Client, category.Id));
    }

    [Fact]
    public async Task CategoryOfAnotherTenant_IsNotFoundAndUnchanged()
    {
        using var adminA = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        using var adminB = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var categoryOfA = await CatalogApi.CreateCategoryAsync(adminA.Client, "Plumbing");
        var path = $"{Route}/{categoryOfA.Id}";

        using var get = await adminB.Client.GetAsync(path, CancellationToken);
        using var update = await adminB.Client.PutAsJsonAsync(path, new { name = "Taken over", version = categoryOfA.Version }, CancellationToken);
        using var deactivate = await CatalogApi.ActAsync(adminB.Client, Route, categoryOfA.Id, "deactivate");

        foreach (var response in new[] { get, update, deactivate })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(response);
            Assert.Equal("service_category_not_found", problem.RootElement.GetProperty("code").GetString());
        }

        Assert.Empty(await CatalogApi.CategoryNamesAsync(adminB.Client));
        Assert.Equal(categoryOfA, await CatalogApi.GetCategoryAsync(adminA.Client, categoryOfA.Id));
    }

    [Fact]
    public async Task Create_WithInvalidName_ReturnsFieldError()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var empty = await CatalogApi.PostCategoryAsync(admin.Client, new { name = " " });
        using var tooLong = await CatalogApi.PostCategoryAsync(admin.Client, new { name = new string('x', 101) });

        foreach (var response in new[] { empty, tooLong })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var problem = await CustomerApi.ReadProblemAsync(response);
            Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("name", out _));
        }
    }

    [Fact]
    public async Task DuplicateName_InArabic_HasArabicMessage()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CatalogApi.CreateCategoryAsync(admin.Client, "سباكة");
        admin.Client.DefaultRequestHeaders.Add("Accept-Language", "ar");

        using var response = await CatalogApi.PostCategoryAsync(admin.Client, new { name = "سباكه" });

        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.Equal(
            "يوجد تصنيف خدمات بهذا الاسم بالفعل. أعد تفعيله إن كان موقوفًا.",
            problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Database_RejectsASecondCategoryWithTheSameNormalizedName()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        var category = await CatalogApi.CreateCategoryAsync(admin.Client, "Plumbing");

        // Copies the row under a new id, as a concurrent request that passed every check in code would.
        await using var connection = new SqlConnection(factory.GetConnectionString("FieldOps"));
        await connection.OpenAsync(CancellationToken);
        await using var command = new SqlCommand(
            """
            INSERT INTO [operations].[ServiceCategories] ([Id], [TenantId], [Name], [SearchName], [IsActive], [CreatedAt])
            SELECT NEWID(), [TenantId], N'PLUMBING', [SearchName], 1, [CreatedAt]
            FROM [operations].[ServiceCategories] WHERE [Id] = @id
            """,
            connection);
        command.Parameters.AddWithValue("@id", category.Id);

        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync(CancellationToken));

        Assert.Equal(2601, error.Number);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;
}
