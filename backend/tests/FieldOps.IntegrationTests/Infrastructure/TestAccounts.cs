using System.Net.Http.Headers;
using System.Net.Http.Json;
using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.Modules.Identity.Application.Registration;

namespace FieldOps.IntegrationTests.Infrastructure;

/// <summary>Creates unique companies and signs their administrators in through the public API.</summary>
internal static class TestAccounts
{
    public const string Password = "Str0ngPassword";

    public static RegisterTenantRequest NewRegistration()
    {
        var id = Guid.NewGuid().ToString("N");
        return new RegisterTenantRequest(
            CompanyName: $"Company {id}",
            FullName: "Company Owner",
            Email: $"owner.{id}@example.com",
            Password: Password,
            TimeZone: "Africa/Cairo",
            Currency: "EGP",
            DefaultLanguage: "en");
    }

    public static async Task<(RegisterTenantRequest Request, RegisterTenantResponse Response)> RegisterAsync(
        HttpClient client, CancellationToken cancellationToken)
    {
        var request = NewRegistration();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<RegisterTenantResponse>(cancellationToken)
            ?? throw new InvalidOperationException("Registration returned no body.");
        return (request, body);
    }

    /// <summary>Registers a new company and returns a client that sends its administrator's access token.</summary>
    public static async Task<HttpClient> CreateSignedInClientAsync(
        FieldOpsApiFactory factory, CancellationToken cancellationToken)
    {
        var client = factory.CreateClient();
        var (registration, _) = await RegisterAsync(client, cancellationToken);

        using var response = await LoginAsync(client, registration.Email, registration.Password, cancellationToken);
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(cancellationToken)
            ?? throw new InvalidOperationException("Login returned no body.");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(login.TokenType, login.AccessToken);
        return client;
    }

    public static Task<HttpResponseMessage> LoginAsync(
        HttpClient client, string email, string password, CancellationToken cancellationToken) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password), cancellationToken);
}
