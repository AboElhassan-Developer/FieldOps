using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FieldOps.Modules.Customers.Application;

namespace FieldOps.IntegrationTests.Customers;

/// <summary>Calls the customers API the way a client does.</summary>
internal static class CustomerApi
{
    public const string Route = "/api/v1/customers";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, object request) =>
        client.PostAsJsonAsync(Route, request, CancellationToken);

    public static async Task<CustomerResponse> CreateAsync(
        HttpClient client, string name, string primaryPhone, string? secondaryPhone = null, string type = "Individual")
    {
        using var response = await PostAsync(client, new { type, name, primaryPhone, secondaryPhone });
        response.EnsureSuccessStatusCode();
        return await ReadAsync<CustomerResponse>(response);
    }

    public static async Task<CustomerResponse> GetAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync($"{Route}/{id}", CancellationToken);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<CustomerResponse>(response);
    }

    public static async Task<IReadOnlyList<string>> SearchNamesAsync(HttpClient client, string query)
    {
        var page = await SearchAsync(client, query);
        return [.. page.Items.Select(item => item.Name)];
    }

    public static async Task<CustomerPage> SearchAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync($"{Route}?{query}", CancellationToken);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<CustomerPage>(response);
    }

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<T>(Json, CancellationToken)
        ?? throw new InvalidOperationException("The response has no body.");

    public static async Task<JsonDocument> ReadProblemAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));

    public sealed record CustomerPage(IReadOnlyList<CustomerSummaryResponse> Items, int Page, int PageSize, int TotalCount);
}
