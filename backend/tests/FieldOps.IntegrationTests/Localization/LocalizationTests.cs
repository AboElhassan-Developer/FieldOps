using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using FieldOps.IntegrationTests.ApiConventions;
using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.SharedKernel.Globalization;
using FieldOps.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;

namespace FieldOps.IntegrationTests.Localization;

public sealed class LocalizationTests(FieldOpsApiFactory factory)
{
    private const string LoginRoute = "/api/v1/auth/login";
    private const string RegisterRoute = "/api/v1/auth/register";
    private const string ProbeRoute = "/api/v1/conventions-probe";

    [Fact]
    public async Task Error_WithArabicAcceptLanguage_IsArabicWithTheSameCode()
    {
        using var response = await SendLoginWithUnknownUserAsync("ar");

        using var problem = await ReadProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("invalid_credentials", Code(problem));
        Assert.Equal("البريد الإلكتروني أو كلمة المرور غير صحيحة.", Detail(problem));
        Assert.Equal("غير مصرّح", Title(problem));
        Assert.Equal("ar", Assert.Single(response.Content.Headers.ContentLanguage));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("en")]
    [InlineData("fr")]
    public async Task Error_WithoutSupportedLanguage_IsEnglish(string? language)
    {
        using var response = await SendLoginWithUnknownUserAsync(language);

        using var problem = await ReadProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("invalid_credentials", Code(problem));
        Assert.Equal("Invalid email or password.", Detail(problem));
        Assert.Equal("Unauthorized", Title(problem));
        Assert.Equal("en", Assert.Single(response.Content.Headers.ContentLanguage));
    }

    [Theory]
    [InlineData("ar-EG")]
    [InlineData("fr;q=0.9, ar;q=0.8")]
    public async Task Error_WithRegionalOrLowerPriorityArabic_IsArabic(string acceptLanguage)
    {
        using var response = await SendLoginWithUnknownUserAsync(acceptLanguage);

        using var problem = await ReadProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("البريد الإلكتروني أو كلمة المرور غير صحيحة.", Detail(problem));
    }

    [Fact]
    public async Task ArabicRequest_ChangesMessageLanguageOnly_NotFormatting()
    {
        using var client = ClientFor("ar");

        var culture = await client.GetFromJsonAsync<ProbeCulture>($"{ProbeRoute}/culture", CancellationToken);

        Assert.NotNull(culture);
        Assert.Equal("ar", culture.UiCulture);
        Assert.Equal("en", culture.Culture);
    }

    [Fact]
    public async Task RequestValidation_InArabic_TranslatesFieldNamesAndMessages()
    {
        using var client = ClientFor("ar");
        var request = TestAccounts.NewRegistration() with { CompanyName = "", TimeZone = "Mars/Olympus" };

        using var response = await client.PostAsJsonAsync(RegisterRoute, request, CancellationToken);

        using var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("validation_failed", Code(problem));
        Assert.Equal("توجد أخطاء في البيانات المُدخلة.", Title(problem));
        var errors = problem.RootElement.GetProperty("errors");

        // Built-in FluentValidation message in Arabic, with the Arabic field name.
        var companyName = FirstError(errors, "companyName");
        Assert.Contains("اسم الشركة", companyName, StringComparison.Ordinal);
        Assert.DoesNotContain("Company", companyName, StringComparison.Ordinal);

        Assert.Equal("أدخل منطقة زمنية صحيحة بصيغة IANA، مثل 'Africa/Cairo'.", FirstError(errors, "timeZone"));
    }

    [Fact]
    public async Task RequestValidation_InEnglish_UsesEnglishFieldNames()
    {
        using var client = ClientFor("en");
        var request = TestAccounts.NewRegistration() with { CompanyName = "" };

        using var response = await client.PostAsJsonAsync(RegisterRoute, request, CancellationToken);

        using var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("'Company name' must not be empty.", FirstError(problem.RootElement.GetProperty("errors"), "companyName"));
    }

    [Fact]
    public async Task PasswordPolicyError_InArabic_IncludesTheRequiredLength()
    {
        using var client = ClientFor("ar");
        var request = TestAccounts.NewRegistration() with { Password = "Ab1" };

        using var response = await client.PostAsJsonAsync(RegisterRoute, request, CancellationToken);

        using var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest);
        var password = problem.RootElement.GetProperty("errors").GetProperty("password")
            .EnumerateArray().Select(message => message.GetString()).ToArray();
        Assert.Contains("يجب ألا تقل كلمة المرور عن 8 أحرف.", password);
    }

    // The empty 401 challenge is turned into ProblemDetails by status code pages, after the rest of the pipeline.
    [Fact]
    public async Task EmptyErrorResponse_InArabic_HasArabicTitle()
    {
        using var client = ClientFor("ar");

        using var response = await client.GetAsync("/api/v1/users", CancellationToken);

        using var problem = await ReadProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("unauthorized", Code(problem));
        Assert.Equal("غير مصرّح", Title(problem));
    }

    [Fact]
    public async Task UnhandledException_InArabic_HasArabicTitle()
    {
        using var client = ClientFor("ar");

        using var response = await client.GetAsync($"{ProbeRoute}/exception", CancellationToken);

        using var problem = await ReadProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal("internal_error", Code(problem));
        Assert.Equal("حدث خطأ أثناء معالجة طلبك.", Title(problem));
    }

    /// <summary>Every business error of every module, including its field errors, has an Arabic translation.</summary>
    [Fact]
    public void EveryBusinessError_HasArabicTranslation()
    {
        var translator = factory.Services.GetRequiredService<MessageTranslator>();
        var errors = ModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(field => field.FieldType == typeof(Error))
            .Select(field => (Name: $"{field.DeclaringType!.Name}.{field.Name}", Error: (Error)field.GetValue(null)!))
            .ToList();
        Assert.NotEmpty(errors);

        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(SupportedLanguages.Arabic);
        try
        {
            var untranslated = errors
                .SelectMany(entry => entry.Error.FieldErrors.Values.SelectMany(messages => messages)
                    .Prepend(entry.Error.Message)
                    .Select(message => (entry.Name, Message: message)))
                .Where(entry => translator.Translate(entry.Message) == entry.Message)
                .Select(entry => $"{entry.Name}: {entry.Message}")
                .ToList();

            Assert.Empty(untranslated);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    private static Assembly[] ModuleAssemblies =>
    [
        typeof(Modules.Identity.AssemblyReference).Assembly,
        typeof(Modules.Identity.Contracts.AssemblyReference).Assembly,
        typeof(Modules.Customers.AssemblyReference).Assembly,
        typeof(Modules.Customers.Contracts.AssemblyReference).Assembly,
        typeof(Modules.Operations.AssemblyReference).Assembly,
        typeof(Modules.Operations.Contracts.AssemblyReference).Assembly,
        typeof(Modules.Billing.AssemblyReference).Assembly,
        typeof(Modules.Billing.Contracts.AssemblyReference).Assembly,
    ];

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private HttpClient ClientFor(string? acceptLanguage)
    {
        var client = factory.CreateClient();
        if (acceptLanguage is not null)
        {
            client.DefaultRequestHeaders.Add("Accept-Language", acceptLanguage);
        }

        return client;
    }

    private async Task<HttpResponseMessage> SendLoginWithUnknownUserAsync(string? acceptLanguage)
    {
        using var client = ClientFor(acceptLanguage);
        return await client.PostAsJsonAsync(
            LoginRoute,
            new { email = $"unknown.{Guid.NewGuid():N}@example.com", password = TestAccounts.Password },
            CancellationToken);
    }

    private static async Task<JsonDocument> ReadProblemAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
    }

    private static string? Code(JsonDocument problem) => problem.RootElement.GetProperty("code").GetString();

    private static string? Title(JsonDocument problem) => problem.RootElement.GetProperty("title").GetString();

    private static string? Detail(JsonDocument problem) => problem.RootElement.GetProperty("detail").GetString();

    private static string? FirstError(JsonElement errors, string field) =>
        errors.GetProperty(field).EnumerateArray().First().GetString();
}
