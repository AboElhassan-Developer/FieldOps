using System.Globalization;
using System.Text;

namespace FieldOps.SharedKernel.Text;

/// <summary>
/// Normalizes names for searching, so spelling variants that people treat as the same name match:
/// Arabic hamza and madda forms (أ إ آ ٱ → ا, ؤ → و, ئ → ي), taa marbuta (ة → ه), alef maqsura (ى → ي),
/// Arabic diacritics and tatweel, Latin accents and case, and repeated spaces.
/// </summary>
/// <remarks>Store the normalized value next to the original and normalize the search term the same way.</remarks>
public static class SearchText
{
    private const char Tatweel = '\u0640';

    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Canonical decomposition splits أ into ا + hamza, é into e + accent, etc.;
        // dropping the combining marks then leaves the base letter.
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark || character == Tatweel)
            {
                continue;
            }

            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character switch
            {
                '\u0671' => '\u0627', // alef wasla → alef
                '\u0629' => '\u0647', // taa marbuta → haa
                '\u0649' => '\u064A', // alef maqsura → yaa
                _ => char.ToLowerInvariant(character),
            });
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
