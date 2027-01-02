using System.Text;

namespace FieldOps.SharedKernel.Text;

/// <summary>
/// Phone numbers are stored as digits with an optional leading <c>+</c>, so the same number typed with spaces,
/// dashes, brackets or Arabic-Indic digits is stored, and found, the same way.
/// </summary>
public static class PhoneNumbers
{
    public const int MinDigits = 6;

    /// <summary>Longest number allowed by E.164.</summary>
    public const int MaxDigits = 15;

    /// <summary>Length of a normalized number: a leading <c>+</c> and <see cref="MaxDigits"/> digits.</summary>
    public const int MaxLength = MaxDigits + 1;

    /// <summary>Search terms with fewer significant digits are not matched against phone numbers.</summary>
    public const int MinSearchDigits = 4;

    /// <summary>
    /// True when the value contains only digits (any script), spaces, <c>- ( ) .</c> and an optional leading
    /// <c>+</c>, with <see cref="MinDigits"/> to <see cref="MaxDigits"/> digits.
    /// </summary>
    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        var digits = 0;
        for (var index = 0; index < trimmed.Length; index++)
        {
            var character = trimmed[index];
            if (char.IsDigit(character))
            {
                digits++;
            }
            else if (!(character is ' ' or '-' or '(' or ')' or '.' || (character == '+' && index == 0)))
            {
                return false;
            }
        }

        return digits is >= MinDigits and <= MaxDigits;
    }

    /// <summary>Digits in ASCII with an optional leading <c>+</c>; call only for values that pass <see cref="IsValid"/>.</summary>
    public static string Normalize(string value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentException("The phone number is not valid.", nameof(value));
        }

        var trimmed = value.Trim();
        return (trimmed.StartsWith('+') ? "+" : string.Empty) + Digits(trimmed);
    }

    /// <summary>
    /// The digits of a search term without leading zeros (so <c>0100…</c> also finds <c>+20100…</c>),
    /// or null when fewer than <see cref="MinSearchDigits"/> remain.
    /// </summary>
    public static string? ToSearchDigits(string term)
    {
        ArgumentNullException.ThrowIfNull(term);

        var digits = Digits(term).TrimStart('0');
        return digits.Length >= MinSearchDigits ? digits : null;
    }

    private static string Digits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsDigit(character))
            {
                builder.Append((char)('0' + (int)char.GetNumericValue(character)));
            }
        }

        return builder.ToString();
    }
}
