using System.Globalization;
using FieldOps.SharedKernel.Security;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace FieldOps.Api.Hosting;

/// <summary>Structured logging (NFR-10): one log event per request, correlated by trace id, user and tenant.</summary>
internal static class Observability
{
    private const string DevelopmentTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}";

    /// <summary>
    /// Levels come from the <c>Serilog</c> configuration section. The console shows readable text in Development
    /// and one JSON object per event elsewhere, which hosting log viewers can search by property.
    /// The logger lives in dependency injection only; the global static logger is not used.
    /// </summary>
    public static IServiceCollection AddObservability(this IServiceCollection services) =>
        services.AddSerilog(ConfigureLogger, preserveStaticLogger: true);

    private static void ConfigureLogger(IServiceProvider serviceProvider, LoggerConfiguration logger)
    {
        logger
            .ReadFrom.Configuration(serviceProvider.GetRequiredService<IConfiguration>())
            .ReadFrom.Services(serviceProvider)
            .Enrich.FromLogContext();

        if (serviceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            logger.WriteTo.Console(outputTemplate: DevelopmentTemplate, formatProvider: CultureInfo.InvariantCulture);
        }
        else
        {
            logger.WriteTo.Console(new CompactJsonFormatter());
        }
    }

    /// <summary>
    /// Logs every request once with method, path, status and duration, plus the user and tenant.
    /// Trace ids are attached to every event and match the <c>traceId</c> returned in ProblemDetails.
    /// Bodies, tokens and passwords are never logged.
    /// </summary>
    public static WebApplication UseRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();

            options.GetLevel = (httpContext, _, exception) =>
                exception is not null || httpContext.Response.StatusCode >= StatusCodes.Status500InternalServerError
                    ? LogEventLevel.Error
                    : httpContext.Request.Path.StartsWithSegments("/health")
                        ? LogEventLevel.Debug
                        : LogEventLevel.Information;

            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                var currentUser = httpContext.RequestServices.GetRequiredService<ICurrentUser>();
                if (currentUser.IsAuthenticated)
                {
                    diagnosticContext.Set("UserId", currentUser.UserId);
                    diagnosticContext.Set("TenantId", currentUser.TenantId);
                }
            };
        });

        return app;
    }
}