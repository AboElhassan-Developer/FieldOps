using System.Net.Http.Json;
using FieldOps.IntegrationTests.Customers;
using FieldOps.Modules.Operations.Application;
using FieldOps.SharedKernel.Paging;

namespace FieldOps.IntegrationTests.Catalog;

/// <summary>Calls the service catalog API the way a client does.</summary>
internal static class CatalogApi
{
    public const string CategoriesRoute = "/api/v1/service-categories";
    public const string ServicesRoute = "/api/v1/services";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> PostCategoryAsync(HttpClient client, object request) =>
        client.PostAsJsonAsync(CategoriesRoute, request, CancellationToken);

    public static async Task<ServiceCategoryResponse> CreateCategoryAsync(HttpClient client, string name)
    {
        using var response = await PostCategoryAsync(client, new { name });
        response.EnsureSuccessStatusCode();
        return await CustomerApi.ReadAsync<ServiceCategoryResponse>(response);
    }

    public static async Task<ServiceCategoryResponse> GetCategoryAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"{CategoriesRoute}/{id}", CancellationToken);
        response.EnsureSuccessStatusCode();
        return await CustomerApi.ReadAsync<ServiceCategoryResponse>(response);
    }

    public static async Task<IReadOnlyList<string>> CategoryNamesAsync(HttpClient client, string query = "")
    {
        using var response = await client.GetAsync($"{CategoriesRoute}?{query}", CancellationToken);
        response.EnsureSuccessStatusCode();
        var page = await CustomerApi.ReadAsync<PagedResult<ServiceCategoryResponse>>(response);
        return [.. page.Items.Select(category => category.Name)];
    }

    public static Task<HttpResponseMessage> PostServiceAsync(HttpClient client, object request) =>
        client.PostAsJsonAsync(ServicesRoute, request, CancellationToken);

    public static async Task<ServiceResponse> CreateServiceAsync(
        HttpClient client, Guid categoryId, string name, decimal defaultPrice = 250m, int estimatedDurationMinutes = 60)
    {
        using var response = await PostServiceAsync(client, new { categoryId, name, defaultPrice, estimatedDurationMinutes });
        response.EnsureSuccessStatusCode();
        return await CustomerApi.ReadAsync<ServiceResponse>(response);
    }

    public static async Task<ServiceResponse> GetServiceAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"{ServicesRoute}/{id}", CancellationToken);
        response.EnsureSuccessStatusCode();
        return await CustomerApi.ReadAsync<ServiceResponse>(response);
    }

    public static async Task<IReadOnlyList<string>> ServiceNamesAsync(HttpClient client, string query = "")
    {
        using var response = await client.GetAsync($"{ServicesRoute}?{query}", CancellationToken);
        response.EnsureSuccessStatusCode();
        var page = await CustomerApi.ReadAsync<PagedResult<ServiceResponse>>(response);
        return [.. page.Items.Select(service => service.Name)];
    }

    /// <summary>Calls deactivate or reactivate on a category or service route.</summary>
    public static Task<HttpResponseMessage> ActAsync(HttpClient client, string route, Guid id, string action) =>
        client.PostAsync($"{route}/{id}/{action}", null, CancellationToken);
}
