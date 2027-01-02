using FieldOps.SharedKernel.Persistence;

namespace FieldOps.Modules.Customers.Domain;

/// <summary>
/// A place where a customer receives service (US-10), part of the <see cref="Customer"/> aggregate and changed only
/// through it. Sites are never deleted, only deactivated, so work orders keep pointing at them.
/// </summary>
public sealed class Site : ITenantOwned, IAuditable
{
    public const int LabelMaxLength = 100;
    public const int AddressLineMaxLength = 300;
    public const int AreaMaxLength = 100;
    public const int CityMaxLength = 100;
    public const int AccessNotesMaxLength = 1000;

    private Site()
    {
    }

    internal Site(Guid customerId, string label, string addressLine, string area, string city, string? accessNotes)
    {
        CustomerId = customerId;
        SetDetails(label, addressLine, area, city, accessNotes);
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; private set; }

    public Guid CustomerId { get; private set; }

    /// <summary>A short name the customer uses, e.g. "Home" or "Main office".</summary>
    public string Label { get; private set; } = string.Empty;

    public string AddressLine { get; private set; } = string.Empty;

    public string Area { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    /// <summary>How to get in, e.g. floor, gate code or a map link.</summary>
    public string? AccessNotes { get; private set; }

    /// <summary>At most one active site per customer; suggested first for new work.</summary>
    public bool IsDefault { get; internal set; }

    public bool IsActive { get; internal set; } = true;

    /// <summary>Changes on every update; a client that edits an older version gets a conflict.</summary>
    public byte[] Version { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public Guid? ModifiedBy { get; private set; }

    internal void SetDetails(string label, string addressLine, string area, string city, string? accessNotes)
    {
        Label = Required(label, LabelMaxLength, nameof(label));
        AddressLine = Required(addressLine, AddressLineMaxLength, nameof(addressLine));
        Area = Required(area, AreaMaxLength, nameof(area));
        City = Required(city, CityMaxLength, nameof(city));

        var notes = string.IsNullOrWhiteSpace(accessNotes) ? null : accessNotes.Trim();
        if (notes?.Length > AccessNotesMaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(accessNotes), "The access notes are too long.");
        }

        AccessNotes = notes;
    }

    private static string Required(string value, int maxLength, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        var trimmed = value.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, maxLength, parameterName);
        return trimmed;
    }
}
