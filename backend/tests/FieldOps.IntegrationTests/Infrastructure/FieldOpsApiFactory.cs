using System.Security.Cryptography;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity;
using FluentValidation;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(FieldOpsApiFactory))]

namespace FieldOps.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the API in memory against a disposable SQL Server container.
/// One instance (and one container) is shared by all tests in the assembly.
/// </summary>
public sealed class FieldOpsApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string SqlServerImage = "mcr.microsoft.com/mssql/server:2025-latest";

    private readonly MsSqlContainer _sqlServer = new MsSqlBuilder(SqlServerImage).Build();

    /// <summary>Random signing key for this test run; tests use it to craft expired or foreign tokens.</summary>
    public string JwtSigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    /// <summary>Every log event the application writes during the test run.</summary>
    public CollectingLogSink Logs { get; } = new();

    public const string JwtIssuer = "FieldOps";
    public const string JwtAudience = "FieldOps";

    private string ConnectionString => GetConnectionString("FieldOps");

    /// <summary>Connection string for a database in the shared test container.</summary>
    public string GetConnectionString(string database) =>
        new SqlConnectionStringBuilder(_sqlServer.GetConnectionString()) { InitialCatalog = database }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        await _sqlServer.StartAsync();

        await using var scope = Services.CreateAsyncScope();
        foreach (var dbContextType in ModuleAssemblies.DbContextTypes)
        {
            await ((DbContext)scope.ServiceProvider.GetRequiredService(dbContextType)).Database.MigrateAsync();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _sqlServer.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // A dedicated environment: development-only configuration such as
        // user secrets is not loaded, so tests never reach a local database.
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{IdentityModule.ConnectionStringName}"] = ConnectionString,

                ["Jwt:Issuer"] = JwtIssuer,
                ["Jwt:Audience"] = JwtAudience,
                ["Jwt:SigningKey"] = JwtSigningKey,

                // All tests share one client address; the limits themselves are tested with dedicated hosts.
                ["RateLimiting:Registration:PermitLimit"] = "1000",
                ["RateLimiting:Login:PermitLimit"] = "1000",
            }));

        // Test-only controllers and validators (e.g. the API conventions probe).
        builder.ConfigureTestServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(FieldOpsApiFactory).Assembly);
            services.AddValidatorsFromAssemblyContaining<FieldOpsApiFactory>();
            services.AddSingleton<ILogEventSink>(Logs);
            services.AddTransient<IStartupFilter, LoopbackRemoteAddressStartupFilter>();
        });
    }
}
