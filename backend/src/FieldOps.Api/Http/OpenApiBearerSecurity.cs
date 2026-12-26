using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace FieldOps.Api.Http;

/// <summary>Describes JWT bearer authentication in the OpenAPI document, so API clients can send a token.</summary>
internal static class OpenApiBearerSecurity
{
    public const string SchemeName = "Bearer";

    public static OpenApiOptions AddBearerSecurityScheme(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Access token returned by POST /api/v1/auth/login.",
            };

            document.Security ??= [];
            document.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(SchemeName, document)] = [],
            });

            return Task.CompletedTask;
        });

        return options;
    }
}
