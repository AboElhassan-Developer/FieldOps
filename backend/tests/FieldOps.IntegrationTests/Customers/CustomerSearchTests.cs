using System.Net;
using FieldOps.IntegrationTests.Infrastructure;

namespace FieldOps.IntegrationTests.Customers;

/// <summary>Each test uses a new company, so results contain only the customers it creates.</summary>
public sealed class CustomerSearchTests(FieldOpsApiFactory factory)
{
    [Theory]
    [InlineData("احمد", "أحمد علي")]
    [InlineData("فاطمه", "فاطمة حسن")]
    [InlineData("مصطفي", "مصطفى سامي")]
    [InlineData("ALI", "Ali Hassan")]
    public async Task ByName_IgnoresSpellingVariantsAndCase(string term, string expected)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CustomerApi.CreateAsync(admin.Client, "أحمد علي", "01001111111");
        await CustomerApi.CreateAsync(admin.Client, "فاطمة حسن", "01002222222");
        await CustomerApi.CreateAsync(admin.Client, "مصطفى سامي", "01003333333");
        await CustomerApi.CreateAsync(admin.Client, "Ali Hassan", "01004444444");

        var names = await CustomerApi.SearchNamesAsync(admin.Client, $"search={Uri.EscapeDataString(term)}");

        Assert.Equal([expected], names);
    }

    [Theory]
    [InlineData("01001234567", "Sara Ali")]
    [InlineData("0100 123 4567", "Sara Ali")]
    [InlineData("100-123", "Sara Ali")]
    [InlineData("٠١٠٠١٢٣", "Sara Ali")]
    [InlineData("0020 100 123 4567", "Sara Ali")]
    [InlineData("0100 999", "Omar Adel")]
    public async Task ByPhone_IgnoresFormattingLeadingZerosAndCountryCode(string term, string expected)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "+20 100 123 4567");
        await CustomerApi.CreateAsync(admin.Client, "Omar Adel", "0122 555 0000", secondaryPhone: "0100 999 8888");

        Assert.Equal([expected], await CustomerApi.SearchNamesAsync(admin.Client, $"search={Uri.EscapeDataString(term)}"));
    }

    [Fact]
    public async Task ByPhone_WithTooFewDigits_DoesNotMatchEveryNumber()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");

        Assert.Empty(await CustomerApi.SearchNamesAsync(admin.Client, "search=0100"));
    }

    // Sorted by name alone the order would be Anas, Hassan, Sara: the prefix match must move ahead.
    [Fact]
    public async Task NamesStartingWithTheTerm_ComeFirst()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CustomerApi.CreateAsync(admin.Client, "Hassan Omar", "01001111111");
        await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01002222222");
        await CustomerApi.CreateAsync(admin.Client, "Anas Samir", "01003333333");
        await CustomerApi.CreateAsync(admin.Client, "Omar Adel", "01004444444");

        Assert.Equal(
            ["Sara Ali", "Anas Samir", "Hassan Omar"],
            await CustomerApi.SearchNamesAsync(admin.Client, "search=sa"));
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("[")]
    public async Task WildcardCharacters_AreMatchedLiterally(string term)
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001234567");

        Assert.Empty(await CustomerApi.SearchNamesAsync(admin.Client, $"search={Uri.EscapeDataString(term)}"));
    }

    [Fact]
    public async Task WithoutATerm_ListsByNameWithPagingAndStatusFilter()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);
        await CustomerApi.CreateAsync(admin.Client, "Mona Ali", "01002222222");
        var inactive = await CustomerApi.CreateAsync(admin.Client, "Ali Hassan", "01003333333");
        await CustomerApi.CreateAsync(admin.Client, "Sara Ali", "01001111111");
        using var deactivated = await admin.Client.PostAsync($"{CustomerApi.Route}/{inactive.Id}/deactivate", null, CancellationToken);
        deactivated.EnsureSuccessStatusCode();

        var firstPage = await CustomerApi.SearchAsync(admin.Client, "pageSize=2");
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(["Ali Hassan", "Mona Ali"], firstPage.Items.Select(item => item.Name));
        Assert.False(firstPage.Items[0].IsActive);

        var secondPage = await CustomerApi.SearchAsync(admin.Client, "pageSize=2&page=2");
        Assert.Equal(["Sara Ali"], secondPage.Items.Select(item => item.Name));

        Assert.Equal(["Mona Ali", "Sara Ali"], await CustomerApi.SearchNamesAsync(admin.Client, "isActive=true"));
        Assert.Equal(["Ali Hassan"], await CustomerApi.SearchNamesAsync(admin.Client, "isActive=false"));
    }

    [Fact]
    public async Task TooLongTerm_IsAValidationError()
    {
        using var admin = await TestAccounts.SignInNewTenantAdminAsync(factory, CancellationToken);

        using var response = await admin.Client.GetAsync($"{CustomerApi.Route}?search={new string('a', 101)}", CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await CustomerApi.ReadProblemAsync(response);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("search", out _), problem.RootElement.GetRawText());
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;
}
