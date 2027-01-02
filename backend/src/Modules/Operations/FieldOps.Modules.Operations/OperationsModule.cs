using FieldOps.Modules.Operations.Application;
using FieldOps.Modules.Operations.Infrastructure.Persistence;
using FieldOps.Modules.Operations.Resources;
using FieldOps.SharedKernel;
using FieldOps.SharedKernel.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FieldOps.Modules.Operations;

public static class OperationsModule
{
    /// <summary>All modules share one database; each keeps its tables and migration history in its own schema.</summary>
    public const string ConnectionStringName = "FieldOps";

    public static IServiceCollection AddOperationsModule(this IServiceCollection services)
    {
        services.AddDbContext<OperationsModuleDbContext>((serviceProvider, options) =>
        {
            var connectionString = serviceProvider.GetRequiredService<IConfiguration>()
                .GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{ConnectionStringName}' is not configured.");

            options.UseSqlServer(connectionString, sql => sql
                    .MigrationsHistoryTable(HistoryRepository.DefaultTableName, OperationsModuleDbContext.Schema)
                    .EnableRetryOnFailure())
                .AddTenantAndAuditInterceptors(serviceProvider);
        });

        services.AddValidatorsFromAssembly(AssemblyReference.Assembly, includeInternalTypes: true);
        services.AddMessageResource<OperationsMessages>();
        services.AddScoped<ServiceCategoryService>();
        services.AddScoped<ServiceCatalogService>();

        return services;
    }
}
