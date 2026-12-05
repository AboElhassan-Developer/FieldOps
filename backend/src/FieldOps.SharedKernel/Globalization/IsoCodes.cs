using System.Globalization;

namespace FieldOps.SharedKernel.Globalization;

/// <summary>Validation of standard codes stored in tenant settings.</summary>
public static class IsoCodes
{
    private static readonly HashSet<string> CurrencyCodes = LoadCurrencyCodes();

    /// <summary>True for an ISO 4217 currency code in upper case, e.g. <c>EGP</c>.</summary>
    public static bool IsCurrencyCode(string? code) => code is not null && CurrencyCodes.Contains(code);

    /// <summary>
    /// True for an IANA time zone id known to the system, e.g. <c>Africa/Cairo</c>.
    /// Windows ids such as <c>Egypt Standard Time</c> are rejected, so stored values are portable across hosts.
    /// </summary>
    public static bool IsIanaTimeZone(string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId)
        && TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out _)
        && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _);

    private static HashSet<string> LoadCurrencyCodes()
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            try
            {
                codes.Add(new RegionInfo(culture.Name).ISOCurrencySymbol);
            }
            catch (ArgumentException)
            {
                // Some specific cultures have no region; they carry no currency.
            }
        }

        return codes;
    }
}
