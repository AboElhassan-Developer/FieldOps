using FieldOps.SharedKernel.Globalization;
using FieldOps.SharedKernel.Persistence;

namespace FieldOps.Modules.Identity.Domain;

public sealed class Tenant : IAuditable
{
    public const int NameMaxLength = 200;
    public const string DefaultInvoicePrefix = "INV";

    private Tenant()
    {
    }

    /// <summary>
    /// Creates an active tenant. Tax rate starts at zero and the invoice prefix at
    /// <see cref="DefaultInvoicePrefix"/>; both are changed later in the tenant settings.
    /// </summary>
    public static Tenant Register(string name, string timeZone, string defaultLanguage, string currency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Trim().Length, NameMaxLength, nameof(name));

        if (!IsoCodes.IsIanaTimeZone(timeZone))
        {
            throw new ArgumentException($"'{timeZone}' is not a supported IANA time zone.", nameof(timeZone));
        }

        if (!SupportedLanguages.IsSupported(defaultLanguage))
        {
            throw new ArgumentException($"'{defaultLanguage}' is not a supported language.", nameof(defaultLanguage));
        }

        if (!IsoCodes.IsCurrencyCode(currency))
        {
            throw new ArgumentException($"'{currency}' is not an ISO 4217 currency code.", nameof(currency));
        }

        return new Tenant
        {
            Name = name.Trim(),
            TimeZone = timeZone,
            DefaultLanguage = defaultLanguage,
            Currency = currency,
            TaxRate = 0m,
            InvoicePrefix = DefaultInvoicePrefix,
        };
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public string Name { get; private set; } = string.Empty;

    public TenantStatus Status { get; private set; } = TenantStatus.Active;

    /// <summary>IANA time zone id, e.g. <c>Africa/Cairo</c>.</summary>
    public string TimeZone { get; private set; } = string.Empty;

    /// <summary>Language code: <c>en</c> or <c>ar</c>.</summary>
    public string DefaultLanguage { get; private set; } = string.Empty;

    /// <summary>ISO 4217 currency code, e.g. <c>EGP</c>.</summary>
    public string Currency { get; private set; } = string.Empty;

    /// <summary>Tax rate as a fraction, e.g. <c>0.1400</c> for 14%.</summary>
    public decimal TaxRate { get; private set; }

    public string InvoicePrefix { get; private set; } = string.Empty;

    /// <summary>Registration date.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public Guid? ModifiedBy { get; private set; }
}
