using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Text;

namespace FieldOps.Modules.Customers.Domain;

/// <summary>
/// A person or company that requests services (US-09). Customers are never deleted, only deactivated,
/// so their work orders and invoices keep pointing at them.
/// </summary>
public sealed class Customer : ITenantOwned, IAuditable
{
    public const int NameMaxLength = 200;
    public const int EmailMaxLength = 256;

    private Customer()
    {
    }

    /// <summary>Creates an active customer. Phone numbers must pass <see cref="PhoneNumbers.IsValid"/>.</summary>
    public static Customer Create(
        CustomerType type, string name, string primaryPhone, string? secondaryPhone, string? email)
    {
        var customer = new Customer();
        customer.SetDetails(type, name, primaryPhone, secondaryPhone, email);
        return customer;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; private set; }

    public CustomerType Type { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary><see cref="Name"/> normalized with <see cref="SearchText"/>; used only for searching.</summary>
    public string SearchName { get; private set; } = string.Empty;

    /// <summary>Normalized: digits with an optional leading <c>+</c>.</summary>
    public string PrimaryPhone { get; private set; } = string.Empty;

    public string? SecondaryPhone { get; private set; }

    public string? Email { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>Changes on every update; a client that edits an older version gets a conflict.</summary>
    public byte[] Version { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public Guid? ModifiedBy { get; private set; }

    public void Update(CustomerType type, string name, string primaryPhone, string? secondaryPhone, string? email) =>
        SetDetails(type, name, primaryPhone, secondaryPhone, email);

    /// <summary>Hides the customer from new work; existing work orders and invoices are unaffected.</summary>
    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;

    private void SetDetails(CustomerType type, string name, string primaryPhone, string? secondaryPhone, string? email)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown customer type.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmedName = name.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmedName.Length, NameMaxLength, nameof(name));

        var trimmedEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (trimmedEmail?.Length > EmailMaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(email), "The email address is too long.");
        }

        Type = type;
        Name = trimmedName;
        SearchName = SearchText.Normalize(trimmedName);
        PrimaryPhone = PhoneNumbers.Normalize(primaryPhone);
        SecondaryPhone = string.IsNullOrWhiteSpace(secondaryPhone) ? null : PhoneNumbers.Normalize(secondaryPhone);
        Email = trimmedEmail;
    }
}
