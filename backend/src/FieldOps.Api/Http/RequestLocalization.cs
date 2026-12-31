using FieldOps.SharedKernel.Globalization;
using Microsoft.AspNetCore.Localization;

namespace FieldOps.Api.Http;

/// <summary>
/// Selects the language of API messages from the <c>Accept-Language</c> header (English when absent or unsupported).
/// </summary>
/// <remarks>
/// The client sends the language it displays, which is the user's saved preference after sign-in; anonymous
/// requests such as sign-in errors are covered too. Only the UI culture (messages) follows the request: the culture
/// used to format numbers and dates stays English, so responses, logs and parsing never depend on the caller
/// (Arabic cultures can use other calendars and digits).
/// </remarks>
internal static class RequestLocalization
{
    public static IServiceCollection AddApiLocalization(this IServiceCollection services) =>
        services.Configure<RequestLocalizationOptions>(options =>
        {
            options.SetDefaultCulture(SupportedLanguages.English);
            options.AddSupportedCultures(SupportedLanguages.English);
            options.AddSupportedUICultures([.. SupportedLanguages.All]);

            // One source of truth: no culture query string or cookie.
            options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];

            // Content-Language tells the client which language the response uses.
            options.ApplyCurrentCultureToResponseHeaders = true;
        });
}
