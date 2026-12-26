using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FieldOps.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Serilog.Events;

namespace FieldOps.IntegrationTests.Hosting;

public sealed class ProductionReadinessTests(FieldOpsApiFactory factory)
{
    private const string LoginRoute = "/api/v1/auth/login";

    [Fact]
    public async Task ForwardedHeaders_WhenDisabled_ClientsCannotFakeTheirAddress()
    {
        await using var host = CreateHost(("RateLimiting:Login:PermitLimit", "2"));
        using var client = host.CreateClient();

        var statusCodes = await LoginFromAsync(client, "203.0.113.1", "203.0.113.2", "203.0.113.3");

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.TooManyRequests], statusCodes);
    }

    [Fact]
    public async Task ForwardedHeaders_FromATrustedProxy_LimitEachClientSeparately()
    {
        await using var host = CreateHost(
            ("RateLimiting:Login:PermitLimit", "2"),
            ("ForwardedHeaders:Enabled", "true"),
            ("ForwardedHeaders:KnownProxies:0", "127.0.0.1"));
        using var client = host.CreateClient();

        var differentClients = await LoginFromAsync(client, "203.0.113.1", "203.0.113.2", "203.0.113.3");
        var sameClient = await LoginFromAsync(client, "203.0.113.4", "203.0.113.4", "203.0.113.4");

        Assert.All(differentClients, status => Assert.Equal(HttpStatusCode.BadRequest, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, sameClient[^1]);
    }

    [Fact]
    public async Task ForwardedHeaders_FromAnUntrustedProxy_AreIgnored()
    {
        await using var host = CreateHost(
            ("RateLimiting:Login:PermitLimit", "2"),
            ("ForwardedHeaders:Enabled", "true"),
            ("ForwardedHeaders:KnownProxies:0", "10.0.0.1"));
        using var client = host.CreateClient();

        var statusCodes = await LoginFromAsync(client, "203.0.113.1", "203.0.113.2", "203.0.113.3");

        Assert.Equal(HttpStatusCode.TooManyRequests, statusCodes[^1]);
    }

    [Fact]
    public async Task Production_DoesNotExposeApiDocumentation_AndSendsHsts()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://fieldops.example") });

        using var scalar = await client.GetAsync("/scalar", CancellationToken);
        using var openApi = await client.GetAsync("/openapi/v1.json", CancellationToken);
        using var health = await client.GetAsync("/health/live", CancellationToken);

        Assert.NotEqual(HttpStatusCode.OK, scalar.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, openApi.StatusCode);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.True(health.Headers.Contains("Strict-Transport-Security"), "Expected an HSTS header in production.");
    }

    [Fact]
    public async Task RequestLog_IdentifiesTheUserAndTenant()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await admin.Client.GetAsync("/api/v1/auth/me", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var logEvent = await WaitForRequestLogAsync(
            e => Is(e, "RequestPath", "/api/v1/auth/me") && Is(e, "UserId", admin.UserId));
        Assert.True(Is(logEvent, "TenantId", admin.TenantId));
        Assert.True(Is(logEvent, "StatusCode", 200));
        Assert.NotNull(logEvent.TraceId);
    }

    [Fact]
    public async Task ErrorLog_CanBeFoundWithTheTraceIdReturnedToTheClient()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/conventions-probe/exception", CancellationToken);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        var traceId = problem.RootElement.GetProperty("traceId").GetString()!;

        var logEvent = await WaitForRequestLogAsync(
            e => e.Level == LogEventLevel.Error && e.TraceId is { } id && traceId.Contains(id.ToHexString(), StringComparison.Ordinal));
        Assert.True(Is(logEvent, "StatusCode", 500));
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> CreateHost(params (string Key, string Value)[] settings) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))));

    // Invalid sign-in bodies: the rate limiter runs before validation, so each request uses up a permit.
    private static async Task<HttpStatusCode[]> LoginFromAsync(HttpClient client, params string[] forwardedFor)
    {
        var statusCodes = new List<HttpStatusCode>();
        foreach (var address in forwardedFor)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, LoginRoute) { Content = JsonContent.Create(new { }) };
            request.Headers.Add("X-Forwarded-For", address);
            using var response = await client.SendAsync(request, CancellationToken);
            statusCodes.Add(response.StatusCode);
        }

        return [.. statusCodes];
    }

    // The request log event is written when the response completes, which can be just after the client has it.
    private async Task<LogEvent> WaitForRequestLogAsync(Func<LogEvent, bool> predicate)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var match = factory.Logs.Events.FirstOrDefault(e => e.Properties.ContainsKey("Elapsed") && predicate(e));
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken);
        }

        throw new Xunit.Sdk.XunitException("The expected request log event was not written.");
    }

    private static bool Is(LogEvent logEvent, string property, object? expected) =>
        logEvent.Properties.TryGetValue(property, out var value)
        && value is ScalarValue scalar
        && Equals(scalar.Value, expected);
}
