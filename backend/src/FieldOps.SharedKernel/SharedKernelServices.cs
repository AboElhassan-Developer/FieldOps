using FieldOps.SharedKernel.Globalization;
using FieldOps.SharedKernel.Paging;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldOps.SharedKernel;

public static class SharedKernelServices
{
    /// <summary>
    /// Registers the current user, the tenant context, the persistence interceptors and message translation
    /// used by every module.
    /// </summary>
    public static IServiceCollection AddSharedKernel(this IServiceCollection services)
    {
        services.AddLocalization();
        services.AddSingleton<MessageTranslator>();
        services.AddMessageResource<SharedMessages>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
        services.AddScoped<ITenantContext, CurrentUserTenantContext>();
        services.AddScoped<TenantSaveChangesInterceptor>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddSingleton<IValidator<PageRequest>, PageRequestValidator>();
        return services;
    }

    /// <summary>Adds tenant assignment and auditing to a module's DbContext.</summary>
    public static DbContextOptionsBuilder AddTenantAndAuditInterceptors(
        this DbContextOptionsBuilder options, IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.AddInterceptors(
            serviceProvider.GetRequiredService<TenantSaveChangesInterceptor>(),
            serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>());
    }
}
