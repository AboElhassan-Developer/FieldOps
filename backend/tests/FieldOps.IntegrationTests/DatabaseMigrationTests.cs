using FieldOps.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldOps.IntegrationTests;

public sealed class DatabaseMigrationTests(FieldOpsApiFactory factory)
{
    public static TheoryData<string> ModuleDbContexts => [.. ModuleAssemblies.DbContextTypes.Select(type => type.Name)];

    [Fact]
    public void EveryModuleWithTablesIsDiscovered() =>
        Assert.Equal(["CustomersModuleDbContext", "IdentityModuleDbContext", "OperationsModuleDbContext"], ModuleAssemblies.DbContextTypes.Select(type => type.Name));

    [Theory]
    [MemberData(nameof(ModuleDbContexts))]
    public async Task AllMigrationsAreApplied(string dbContextName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = Resolve(scope, dbContextName);

        var pending = await dbContext.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(pending);
    }

    [Theory]
    [MemberData(nameof(ModuleDbContexts))]
    public async Task ModelHasNoChangesMissingFromMigrations(string dbContextName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = Resolve(scope, dbContextName);

        Assert.False(
            dbContext.Database.HasPendingModelChanges(),
            $"The model of {dbContextName} has changed since the last migration. Add a new migration.");
    }

    internal static DbContext Resolve(AsyncServiceScope scope, string dbContextName) =>
        (DbContext)scope.ServiceProvider.GetRequiredService(
            ModuleAssemblies.DbContextTypes.Single(type => type.Name == dbContextName));
}
