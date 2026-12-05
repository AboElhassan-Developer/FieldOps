namespace FieldOps.SharedKernel.Globalization;

/// <summary>Languages supported by the user interface and API messages.</summary>
public static class SupportedLanguages
{
    public const string English = "en";
    public const string Arabic = "ar";

    public static IReadOnlyList<string> All { get; } = [English, Arabic];

    public static bool IsSupported(string? language) => language is not null && All.Contains(language);
}
