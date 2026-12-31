using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FieldOps.SharedKernel.Globalization;
using FieldOps.SharedKernel.Security;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace FieldOps.Api.Http;

/// <summary>HTTP conventions applied to every endpoint: routing, JSON, validation and error responses.</summary>
internal static class ApiConventions
{
    public static IServiceCollection AddApiConventions(this IServiceCollection services)
    {
        services.AddRouting(options => options.LowercaseUrls = true);

        services
            .AddControllers(options =>
            {
                options.Conventions.Add(new RouteTokenTransformerConvention(new KebabCaseParameterTransformer()));
                options.Filters.Add<ValidationFilter>();

                // FluentValidation is the single place for request rules (including required fields),
                // and model binding errors are keyed by JSON property names, like validation errors.
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
                options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());
            })
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        services.AddApiLocalization();

        // Every error response, including unhandled exceptions and empty 404/405 responses,
        // is written as ProblemDetails (RFC 9457) with a stable "code" and the request "traceId".
        // Texts are translated into the request language here; the code never changes.
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var problem = context.ProblemDetails;
            if (!problem.Extensions.ContainsKey(ErrorCodes.ExtensionKey))
            {
                problem.Extensions[ErrorCodes.ExtensionKey] = problem is HttpValidationProblemDetails
                    ? ErrorCodes.ValidationFailed
                    : ErrorCodeFor(problem.Status);
            }

            Translate(problem, context.HttpContext.RequestServices.GetRequiredService<MessageTranslator>());
        });

        // Secure by default: every endpoint requires an authenticated user unless it explicitly allows
        // anonymous access, so a forgotten [Authorize] attribute can never expose an endpoint.
        // Users with a temporary password can only reach endpoints that opt in to it (change password, profile).
        var signedInWithPermanentPassword = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PasswordChangedRequirement())
            .Build();

        services.AddAuthorizationBuilder()
            .SetDefaultPolicy(signedInWithPermanentPassword)
            .SetFallbackPolicy(signedInWithPermanentPassword)
            .AddPolicy(AuthorizationPolicies.AllowPendingPasswordChange, policy => policy.RequireAuthenticatedUser());
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationResultHandler>();

        // Rejected requests get an empty 429, which status code pages turn into ProblemDetails.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };
        });

        return services;
    }

    public static WebApplication UseApiConventions(this WebApplication app)
    {
        // Before the error handlers: they write their responses after the rest of the pipeline has returned,
        // and only middleware that runs earlier still has the request language set at that point.
        app.UseRequestLocalization();

        // Unhandled exceptions are logged and returned as a generic 500 without internal details.
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        return app;
    }

    private static void Translate(ProblemDetails problem, MessageTranslator translator)
    {
        if (problem.Title is not null)
        {
            problem.Title = translator.Translate(problem.Title);
        }

        if (problem.Detail is not null)
        {
            problem.Detail = translator.Translate(problem.Detail);
        }

        if (problem is HttpValidationProblemDetails validation)
        {
            foreach (var (field, messages) in validation.Errors.ToArray())
            {
                validation.Errors[field] = [.. messages.Select(translator.Translate)];
            }
        }
    }

    private static string ErrorCodeFor(int? statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => ErrorCodes.BadRequest,
        StatusCodes.Status401Unauthorized => ErrorCodes.Unauthorized,
        StatusCodes.Status403Forbidden => ErrorCodes.Forbidden,
        StatusCodes.Status404NotFound => ErrorCodes.NotFound,
        StatusCodes.Status405MethodNotAllowed => ErrorCodes.MethodNotAllowed,
        StatusCodes.Status409Conflict => ErrorCodes.Conflict,
        StatusCodes.Status415UnsupportedMediaType => ErrorCodes.UnsupportedMediaType,
        StatusCodes.Status429TooManyRequests => ErrorCodes.TooManyRequests,
        >= StatusCodes.Status500InternalServerError => ErrorCodes.InternalError,
        _ => ErrorCodes.Unknown,
    };
}
