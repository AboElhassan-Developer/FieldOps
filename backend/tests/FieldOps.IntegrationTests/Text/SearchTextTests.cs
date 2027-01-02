using FieldOps.SharedKernel.Text;

namespace FieldOps.IntegrationTests.Text;

public sealed class SearchTextTests
{
    [Theory]
    [InlineData("أحمد", "احمد")]
    [InlineData("إيمان", "ايمان")]
    [InlineData("آمال", "امال")]
    [InlineData("ٱلنور", "النور")]
    [InlineData("فاطمة", "فاطمه")]
    [InlineData("مصطفى", "مصطفي")]
    [InlineData("مؤمن", "مومن")]
    [InlineData("هانئ", "هاني")]
    [InlineData("مُحَمَّد", "محمد")]
    [InlineData("محـــمد", "محمد")]
    [InlineData("  José   GARCÍA ", "jose garcia")]
    public void Normalize_TreatsSpellingVariantsAsTheSameName(string name, string expected) =>
        Assert.Equal(expected, SearchText.Normalize(name));

    [Fact]
    public void Normalize_KeepsLettersThatDistinguishNames() =>
        Assert.NotEqual(SearchText.Normalize("سامر"), SearchText.Normalize("سامي"));
}
