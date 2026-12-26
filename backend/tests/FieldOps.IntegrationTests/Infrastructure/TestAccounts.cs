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
        FieldOpsApiFactory factory, CancellationToken cancellationToken) =>
        (await SignInNewTenantAdminAsync(factory, cancellationToken)).Client;

    /// <summary>Registers a new company and signs its administrator in.</summary>
    public static async Task<SignedInUser> SignInNewTenantAdminAsync(
        FieldOpsApiFactory factory, CancellationToken cancellationToken)
    {
        using var anonymous = factory.CreateClient();
        var (registration, account) = await RegisterAsync(anonymous, cancellationToken);
        var client = await SignInAsync(factory, registration.Email, registration.Password, cancellationToken);
        return new SignedInUser(client, registration.Email, account.TenantId, account.UserId);
    }

    /// <summary>Returns a client that sends the access token of the given user.</summary>
    public static async Task<HttpClient> SignInAsync(
        FieldOpsApiFactory factory, string email, string password, CancellationToken cancellationToken)
    {
        var client = factory.CreateClient();
        using var response = await LoginAsync(client, email, password, cancellationToken);
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(cancellationToken)
            ?? throw new InvalidOperationException("Login returned no body.");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(login.TokenType, login.AccessToken);
        return client;
    }

    /// <summary>Replaces a temporary password and switches the client to the returned access token.</summary>
    public static async Task ChangePasswordAsync(
        HttpClient client, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/v1/account/change-password", new { currentPassword, newPassword }, cancellationToken);
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(cancellationToken)
            ?? throw new InvalidOperationException("Change password returned no body.");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(login.TokenType, login.AccessToken);
    }

    public static Task<HttpResponseMessage> LoginAsync(
        HttpClient client, string email, string password, CancellationToken cancellationToken) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password), cancellationToken);
}

/// <summary>A signed-in user and the client that sends their access token.</summary>
internal sealed record SignedInUser(HttpClient Client, string Email, Guid TenantId, Guid UserId) : IDisposable
{
    public void Dispose() => Client.Dispose();
}
