using FieldOps.Modules.Customers.Application;
using FieldOps.Modules.Customers.Infrastructure.Persistence;
using FieldOps.Modules.Customers.Resources;
using FieldOps.SharedKernel;
using FieldOps.SharedKernel.Globalization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FieldOps.Modules.Customers;

public static class CustomersModule
{
    /// <summary>All modules share one database; each keeps its tables and migration history in its own schema.</summary>
    public const string ConnectionStringName = "FieldOps";

    public static IServiceCollection AddCustomersModule(this IServiceCollection services)
    {
        services.AddDbContext<CustomersModuleDbContext>((serviceProvider, options) =>
        {
            var connectionString = serviceProvider.GetRequiredService<IConfiguration>()
                .GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{ConnectionStringName}' is not configured.");

            options.UseSqlServer(connectionString, sql => sql
                    .MigrationsHistoryTable(HistoryRepository.DefaultTableName, CustomersModuleDbContext.Schema)
                    .EnableRetryOnFailure())
                .AddTenantAndAuditInterceptors(serviceProvider);
        });

        services.AddValidatorsFromAssembly(AssemblyReference.Assembly, includeInternalTypes: true);
        services.AddMessageResource<CustomersMessages>();
        services.AddScoped<CustomerService>();
        services.AddScoped<SiteService>();

        return services;
    }
}
