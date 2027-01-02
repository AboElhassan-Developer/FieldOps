using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Text;

namespace FieldOps.Modules.Operations.Domain;

/// <summary>
/// A group of services, such as air conditioning or plumbing (US-12). Technician skills refer to categories.
/// Categories are never deleted, only deactivated.
/// </summary>
public sealed class ServiceCategory : ITenantOwned, IAuditable
{
    public const int NameMaxLength = 100;

    private ServiceCategory()
    {
    }

    public static ServiceCategory Create(string name)
    {
        var category = new ServiceCategory();
        category.Rename(name);
        return category;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// <see cref="Name"/> normalized with <see cref="SearchText"/>; unique per tenant, so spelling variants of
    /// one name are rejected as duplicates.
    /// </summary>
    public string SearchName { get; private set; } = string.Empty;

    public bool IsActive { get; private set; } = true;

    /// <summary>Changes on every update; a client that edits an older version gets a conflict.</summary>
    public byte[] Version { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public Guid? ModifiedBy { get; private set; }

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, NameMaxLength, nameof(name));

        Name = trimmed;
        SearchName = SearchText.Normalize(trimmed);
    }

    /// <summary>Callers check first that the category has no active services.</summary>
    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;
}
