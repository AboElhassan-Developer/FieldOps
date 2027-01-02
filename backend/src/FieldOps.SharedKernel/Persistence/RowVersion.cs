namespace FieldOps.SharedKernel.Persistence;

/// <summary>
/// A row version as sent to clients: Base64 of SQL Server's 8-byte <c>rowversion</c>. Clients send it back
/// unchanged when updating, and a newer version on the server is reported as a conflict.
/// </summary>
public static class RowVersion
{
    private const int RowVersionLength = 8;

    public static string ToText(byte[] version) => Convert.ToBase64String(version);

    public static bool IsValid(string? text) => TryParse(text, out _);

    public static bool TryParse(string? text, out byte[] version)
    {
        version = new byte[RowVersionLength];
        return text is not null
            && Convert.TryFromBase64String(text, version, out var written)
            && written == RowVersionLength;
    }
}
