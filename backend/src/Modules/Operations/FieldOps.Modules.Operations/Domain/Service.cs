using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Text;

namespace FieldOps.Modules.Operations.Domain;

/// <summary>
/// A service the company offers, with a default price and an estimated duration (US-12). Work orders copy the
/// name and price when they are created, so later changes do not alter existing work orders.
/// Services are never deleted, only deactivated.
/// </summary>
public sealed class Service : ITenantOwned, IAuditable
{
    public const int NameMaxLength = 200;
    public const int MinDurationMinutes = 5;
    public const int MaxDurationMinutes = 24 * 60;

    /// <summary>Prices are stored as <c>decimal(18,2)</c>.</summary>
    public const int PricePrecision = 18;
    public const int PriceScale = 2;

    private Service()
    {
    }

    public static Service Create(Guid categoryId, string name, decimal defaultPrice, int estimatedDurationMinutes)
    {
        var service = new Service();
        service.Update(categoryId, name, defaultPrice, estimatedDurationMinutes);
        return service;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; private set; }

    public Guid CategoryId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// <see cref="Name"/> normalized with <see cref="SearchText"/>; unique per category, so spelling variants of
    /// one name are rejected as duplicates.
    /// </summary>
    public string SearchName { get; private set; } = string.Empty;

    /// <summary>In the tenant's currency.</summary>
    public decimal DefaultPrice { get; private set; }

    public int EstimatedDurationMinutes { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>Changes on every update; a client that edits an older version gets a conflict.</summary>
    public byte[] Version { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public Guid? ModifiedBy { get; private set; }

    /// <summary>Callers check first that the category exists and, when it changes, that it is active.</summary>
    public void Update(Guid categoryId, string name, decimal defaultPrice, int estimatedDurationMinutes)
    {
        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("A category is required.", nameof(categoryId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, NameMaxLength, nameof(name));
        ArgumentOutOfRangeException.ThrowIfNegative(defaultPrice);
        if (decimal.Round(defaultPrice, PriceScale) != defaultPrice)
        {
            throw new ArgumentOutOfRangeException(nameof(defaultPrice), defaultPrice, "Prices have at most two decimals.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(estimatedDurationMinutes, MinDurationMinutes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(estimatedDurationMinutes, MaxDurationMinutes);

        CategoryId = categoryId;
        Name = trimmed;
        SearchName = SearchText.Normalize(trimmed);
        DefaultPrice = defaultPrice;
        EstimatedDurationMinutes = estimatedDurationMinutes;
    }

    /// <summary>Hides the service from new work orders; existing work orders keep their copy.</summary>
    public void Deactivate() => IsActive = false;

    /// <summary>Callers check first that the category is active.</summary>
    public void Reactivate() => IsActive = true;
}
