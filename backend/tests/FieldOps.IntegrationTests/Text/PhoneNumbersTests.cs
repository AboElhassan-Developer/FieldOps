using FieldOps.SharedKernel.Text;

namespace FieldOps.IntegrationTests.Text;

public sealed class PhoneNumbersTests
{
    [Theory]
    [InlineData("0100 123 4567", "01001234567")]
    [InlineData(" +20 (100) 123-4567 ", "+201001234567")]
    [InlineData("02.2345.6789", "0223456789")]
    [InlineData("٠١٠٠١٢٣٤٥٦٧", "01001234567")]
    [InlineData("123456", "123456")]
    public void Normalize_KeepsDigitsAndALeadingPlus(string value, string expected)
    {
        Assert.True(PhoneNumbers.IsValid(value));
        Assert.Equal(expected, PhoneNumbers.Normalize(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("call me")]
    [InlineData("12345")]
    [InlineData("1234567890123456")]
    [InlineData("+")]
    [InlineData("0100+1234567")]
    [InlineData("0100/1234567")]
    public void IsValid_RejectsOtherValues(string? value) => Assert.False(PhoneNumbers.IsValid(value));

    [Theory]
    [InlineData("0100 123", "100123")]
    [InlineData("+20 100", "20100")]
    [InlineData("٠١٠٠١٢", "10012")]
    [InlineData("0100", null)]
    [InlineData("Sara", null)]
    public void ToSearchDigits_DropsLeadingZerosAndIgnoresShortTerms(string term, string? expected) =>
        Assert.Equal(expected, PhoneNumbers.ToSearchDigits(term));
}
