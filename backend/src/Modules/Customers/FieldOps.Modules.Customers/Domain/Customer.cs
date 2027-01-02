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

    /// <summary>Keeps a customer's site list small enough to return in one response.</summary>
    public const int MaxSites = 50;

    private readonly List<Site> _sites = [];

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

    /// <summary>Loaded only by site operations.</summary>
    public IReadOnlyCollection<Site> Sites => _sites;

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public Guid? ModifiedBy { get; private set; }

    public void Update(CustomerType type, string name, string primaryPhone, string? secondaryPhone, string? email) =>
        SetDetails(type, name, primaryPhone, secondaryPhone, email);

    /// <summary>Hides the customer from new work; existing work orders and invoices are unaffected.</summary>
    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;

    /// <summary>
    /// Adds an active site; it becomes the default when the customer has none. Fails when the customer already has
    /// <see cref="MaxSites"/> sites. Requires <see cref="Sites"/> to be loaded.
    /// </summary>
    public Site? AddSite(string label, string addressLine, string area, string city, string? accessNotes)
    {
        if (_sites.Count >= MaxSites)
        {
            return null;
        }

        var site = new Site(Id, label, addressLine, area, city, accessNotes);
        _sites.Add(site);
        AssignDefaultIfMissing(site);
        return site;
    }

    /// <summary>Makes an active site the default and removes the flag from the previous default.</summary>
    /// <returns>False when the site is inactive.</returns>
    public bool SetDefaultSite(Site site)
    {
        ArgumentNullException.ThrowIfNull(site);
        EnsureOwnSite(site);

        if (!site.IsActive)
        {
            return false;
        }

        foreach (var other in _sites.Where(other => other.IsDefault && other != site))
        {
            other.IsDefault = false;
        }

        site.IsDefault = true;
        return true;
    }

    /// <summary>An inactive site cannot be the default; the customer then has no default until one is chosen.</summary>
    public void DeactivateSite(Site site)
    {
        ArgumentNullException.ThrowIfNull(site);
        EnsureOwnSite(site);

        site.IsActive = false;
        site.IsDefault = false;
    }

    /// <summary>The site becomes the default when the customer has none.</summary>
    public void ReactivateSite(Site site)
    {
        ArgumentNullException.ThrowIfNull(site);
        EnsureOwnSite(site);

        site.IsActive = true;
        AssignDefaultIfMissing(site);
    }

    public void UpdateSite(Site site, string label, string addressLine, string area, string city, string? accessNotes)
    {
        ArgumentNullException.ThrowIfNull(site);
        EnsureOwnSite(site);
        site.SetDetails(label, addressLine, area, city, accessNotes);
    }

    private void AssignDefaultIfMissing(Site site)
    {
        if (site.IsActive && !_sites.Any(other => other.IsDefault))
        {
            site.IsDefault = true;
        }
    }

    private void EnsureOwnSite(Site site)
    {
        if (!_sites.Contains(site))
        {
            throw new InvalidOperationException("The site belongs to another customer.");
        }
    }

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
