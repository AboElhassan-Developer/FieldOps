using System.Net.Http.Json;
using FieldOps.Modules.Customers.Application;

namespace FieldOps.IntegrationTests.Customers;

/// <summary>Calls the customer sites API the way a client does.</summary>
internal static class SiteApi
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public static string Route(Guid customerId) => $"{CustomerApi.Route}/{customerId}/sites";

    public static string Route(Guid customerId, Guid siteId) => $"{Route(customerId)}/{siteId}";

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid customerId, object request) =>
        client.PostAsJsonAsync(Route(customerId), request, CancellationToken);

    public static async Task<SiteResponse> CreateAsync(HttpClient client, Guid customerId, string label)
    {
        using var response = await PostAsync(client, customerId, new
        {
            label,
            addressLine = "12 Nile Street",
            area = "Maadi",
            city = "Cairo",
        });
        response.EnsureSuccessStatusCode();
        return await CustomerApi.ReadAsync<SiteResponse>(response);
    }

    public static async Task<SiteResponse> GetAsync(HttpClient client, Guid customerId, Guid siteId)
    {
        using var response = await client.GetAsync(Route(customerId, siteId), CancellationToken);
        response.EnsureSuccessStatusCode();
        return await CustomerApi.ReadAsync<SiteResponse>(response);
    }

    public static async Task<IReadOnlyList<SiteResponse>> ListAsync(HttpClient client, Guid customerId)
    {
        using var response = await client.GetAsync(Route(customerId), CancellationToken);
        response.EnsureSuccessStatusCode();
        return await CustomerApi.ReadAsync<IReadOnlyList<SiteResponse>>(response);
    }

    /// <summary>Calls set-default, deactivate or reactivate.</summary>
    public static Task<HttpResponseMessage> ActAsync(HttpClient client, Guid customerId, Guid siteId, string action) =>
        client.PostAsync($"{Route(customerId, siteId)}/{action}", null, CancellationToken);

    /// <summary>Returns the labels of the default sites, in list order.</summary>
    public static async Task<IReadOnlyList<string>> DefaultLabelsAsync(HttpClient client, Guid customerId) =>
        [.. (await ListAsync(client, customerId)).Where(site => site.IsDefault).Select(site => site.Label)];
}
