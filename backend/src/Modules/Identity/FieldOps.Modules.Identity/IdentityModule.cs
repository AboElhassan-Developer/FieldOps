using System.Threading.RateLimiting;
using FieldOps.Modules.Identity.Application.Registration;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FieldOps.Modules.Identity;

public static class IdentityModule
{
    public const string ConnectionStringName = "FieldOps";

    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddDbContext<IdentityModuleDbContext>((serviceProvider, options) =>
        {
            var connectionString = serviceProvider.GetRequiredService<IConfiguration>()
                .GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{ConnectionStringName}' is not configured.");

            options.UseSqlServer(connectionString, sql => sql
                .MigrationsHistoryTable(HistoryRepository.DefaultTableName, IdentityModuleDbContext.Schema)
                .EnableRetryOnFailure());
        });

        services.AddHealthChecks()
            .AddDbContextCheck<IdentityModuleDbContext>("identity-database", tags: [HealthCheckTags.Ready]);

        // Identity core only (user and role management, password hashing); authentication uses JWT.
        services
            .AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<Role>()
            .AddEntityFrameworkStores<IdentityModuleDbContext>();

        services.AddValidatorsFromAssembly(AssemblyReference.Assembly, includeInternalTypes: true);
        services.AddScoped<TenantRegistrationService>();

        AddRegistrationRateLimiting(services);

        return services;
    }

    private static void AddRegistrationRateLimiting(IServiceCollection services)
    {
        services.AddOptions<RegistrationRateLimitOptions>()
            .BindConfiguration(RegistrationRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit > 0 && options.Window > TimeSpan.Zero, "Invalid registration rate limit.")
            .ValidateOnStart();

        // Fixed window per client IP address.
        services.AddRateLimiter(options => options.AddPolicy(RegistrationRateLimitOptions.PolicyName, httpContext =>
        {
            var settings = httpContext.RequestServices.GetRequiredService<IOptions<RegistrationRateLimitOptions>>().Value;

            return RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = settings.PermitLimit,
                    Window = settings.Window,
                    QueueLimit = 0,
                });
        }));
    }
}
