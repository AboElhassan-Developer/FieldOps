namespace FieldOps.Modules.Identity.Application.Registration;

/// <summary>Registers a company and its first administrator.</summary>
/// <param name="CompanyName">Company (tenant) display name.</param>
/// <param name="FullName">Administrator's full name.</param>
/// <param name="Email">Administrator's email; used to sign in and unique across the platform.</param>
/// <param name="Password">At least 8 characters with upper case, lower case and a digit.</param>
/// <param name="TimeZone">IANA time zone id, e.g. <c>Africa/Cairo</c>.</param>
/// <param name="Currency">ISO 4217 currency code, e.g. <c>EGP</c>.</param>
/// <param name="DefaultLanguage"><c>en</c> or <c>ar</c>.</param>
public sealed record RegisterTenantRequest(
    string CompanyName,
    string FullName,
    string Email,
    string Password,
    string TimeZone,
    string Currency,
    string DefaultLanguage);

public sealed record RegisterTenantResponse(Guid TenantId, Guid UserId);
