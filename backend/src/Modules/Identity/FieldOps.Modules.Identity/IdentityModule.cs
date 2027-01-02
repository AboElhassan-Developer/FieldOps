using System.Threading.RateLimiting;
using FieldOps.Modules.Identity.Application;
using FieldOps.Modules.Identity.Application.Account;
using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.Modules.Identity.Application.Registration;
using FieldOps.Modules.Identity.Application.Team;
using FieldOps.Modules.Identity.Contracts;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.Modules.Identity.Infrastructure.RateLimiting;
using FieldOps.Modules.Identity.Resources;
using FieldOps.SharedKernel;
using FieldOps.SharedKernel.Globalization;
using FieldOps.SharedKernel.Security;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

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
                    .EnableRetryOnFailure())
                .AddTenantAndAuditInterceptors(serviceProvider);
        });

        services.AddHealthChecks()
            .AddDbContextCheck<IdentityModuleDbContext>("identity-database", tags: [HealthCheckTags.Ready]);

        // Identity core only (user and role management, password hashing, lockout); authentication uses JWT.
        services
            .AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<Role>()
            .AddErrorDescriber<LocalizedIdentityErrorDescriber>()
            .AddEntityFrameworkStores<IdentityModuleDbContext>();

        AddJwtAuthentication(services);

        services.AddAuthorizationBuilder()
            .AddPolicy(IdentityPolicies.TenantAdmin, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(IdentityRoles.TenantAdmin)
                .AddRequirements(new PasswordChangedRequirement()))
            .AddPolicy(IdentityPolicies.TenantAdminOrDispatcher, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(IdentityRoles.TenantAdmin, IdentityRoles.Dispatcher)
                .AddRequirements(new PasswordChangedRequirement()));

        services.AddValidatorsFromAssembly(AssemblyReference.Assembly, includeInternalTypes: true);
        services.AddMessageResource<IdentityMessages>();
        services.AddOptions<RegistrationOptions>().BindConfiguration(RegistrationOptions.SectionName);
        services.AddScoped<TenantRegistrationService>();
        services.AddScoped<LoginService>();
        services.AddScoped<SessionService>();
        services.AddScoped<TeamService>();
        services.AddScoped<AccountService>();
        services.AddScoped<UserProfileService>();

        AddRateLimitPolicy(services, IdentityRateLimitPolicies.Registration, "RateLimiting:Registration", 5, TimeSpan.FromHours(1));
        AddRateLimitPolicy(services, IdentityRateLimitPolicies.Login, "RateLimiting:Login", 10, TimeSpan.FromMinutes(1));

        return services;
    }

    private static void AddJwtAuthentication(IServiceCollection services)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<AccessTokenIssuer>();

        services.AddOptions<RefreshTokenOptions>()
            .BindConfiguration(RefreshTokenOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var settings = jwtOptions.Value;

                // Keep claim names exactly as issued ("sub", "role") instead of mapping them to long URIs.
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = settings.Issuer,
                    ValidAudience = settings.Audience,
                    IssuerSigningKey = AccessTokenIssuer.CreateSigningKey(settings),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = FieldOpsClaimTypes.UserId,
                    RoleClaimType = FieldOpsClaimTypes.Role,

                    // Tokens are issued and validated by the same service, so little clock tolerance is needed.
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });
    }

    // Fixed window per client IP address; defaults can be overridden in configuration.
    private static void AddRateLimitPolicy(
        IServiceCollection services, string policyName, string configurationSection, int permitLimit, TimeSpan window)
    {
        services.AddOptions<FixedWindowRateLimitOptions>(policyName)
            .Configure(options =>
            {
                options.PermitLimit = permitLimit;
                options.Window = window;
            })
            .BindConfiguration(configurationSection)
            .Validate(options => options.PermitLimit > 0 && options.Window > TimeSpan.Zero, $"Invalid rate limit '{policyName}'.")
            .ValidateOnStart();

        services.AddRateLimiter(options => options.AddPolicy(policyName, httpContext =>
        {
            var settings = httpContext.RequestServices
                .GetRequiredService<IOptionsMonitor<FixedWindowRateLimitOptions>>()
                .Get(policyName);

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
