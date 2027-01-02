using System.Text.RegularExpressions;
using FieldOps.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace FieldOps.IntegrationTests;

/// <summary>
/// Deployments apply migrations with an idempotent SQL script run batch by batch (as sqlcmd does),
/// not with <c>Migrate()</c>. SQL Server compiles a whole batch before running it, so a statement that uses
/// a column added earlier in the same batch fails only in the script. These tests run the real script.
/// </summary>
public sealed partial class MigrationScriptTests(FieldOpsApiFactory factory)
{
    [Theory]
    [MemberData(nameof(DatabaseMigrationTests.ModuleDbContexts), MemberType = typeof(DatabaseMigrationTests))]
    public async Task IdempotentScript_AppliesToAnEmptyDatabaseAndCanRunAgain(string dbContextName)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = DatabaseMigrationTests.Resolve(scope, dbContextName);
        var script = dbContext.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        var migrationCount = dbContext.Database.GetMigrations().Count();
        var schema = dbContext.Model.GetDefaultSchema();

        var database = $"FieldOpsScript_{Guid.NewGuid():N}";
        await ExecuteAsync(factory.GetConnectionString("master"), [$"CREATE DATABASE [{database}]"], cancellationToken);
        var connectionString = factory.GetConnectionString(database);

        await ExecuteAsync(connectionString, SplitBatches(script), cancellationToken);
        await ExecuteAsync(connectionString, SplitBatches(script), cancellationToken);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var history = new SqlCommand($"SELECT COUNT(*) FROM [{schema}].[__EFMigrationsHistory]", connection);
        Assert.Equal(migrationCount, (int)(await history.ExecuteScalarAsync(cancellationToken))!);
    }

    // sqlcmd splits a script on lines containing only GO and sends each batch separately.
    private static string[] SplitBatches(string script) =>
        BatchSeparator().Split(script).Where(batch => !string.IsNullOrWhiteSpace(batch)).ToArray();

    private static async Task ExecuteAsync(string connectionString, IEnumerable<string> batches, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        foreach (var batch in batches)
        {
            await using var command = new SqlCommand(batch, connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex BatchSeparator();
}
