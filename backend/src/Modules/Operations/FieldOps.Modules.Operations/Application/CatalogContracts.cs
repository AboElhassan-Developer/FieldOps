namespace FieldOps.Modules.Operations.Application;

public sealed record CreateServiceCategoryRequest(string Name);

/// <param name="Version">The <c>version</c> of the category as last read; a newer version on the server is a conflict.</param>
public sealed record UpdateServiceCategoryRequest(string Name, string Version);

/// <summary>Filters for listing categories (<c>?search=&amp;isActive=</c>); combined with the page parameters.</summary>
public sealed class ServiceCategorySearchRequest
{
    public const int SearchMaxLength = 100;

    /// <summary>Part of the name, ignoring Arabic spelling variants, accents and case.</summary>
    public string? Search { get; init; }

    /// <summary>Only active (<c>true</c>) or only inactive (<c>false</c>) categories; all when omitted.</summary>
    public bool? IsActive { get; init; }
}

/// <param name="Version">Send it back when updating the category.</param>
public sealed record ServiceCategoryResponse(
    Guid Id,
    string Name,
    bool IsActive,
    string Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

/// <summary>Service details accepted by create and update.</summary>
public interface IServiceDetails
{
    Guid CategoryId { get; }

    string Name { get; }

    /// <summary>In the tenant's currency, with at most two decimals; zero for free services.</summary>
    decimal DefaultPrice { get; }

    /// <summary>From 5 minutes to 24 hours.</summary>
    int EstimatedDurationMinutes { get; }
}

public sealed record CreateServiceRequest(
    Guid CategoryId,
    string Name,
    decimal DefaultPrice,
    int EstimatedDurationMinutes) : IServiceDetails;

/// <param name="Version">The <c>version</c> of the service as last read; a newer version on the server is a conflict.</param>
public sealed record UpdateServiceRequest(
    Guid CategoryId,
    string Name,
    decimal DefaultPrice,
    int EstimatedDurationMinutes,
    string Version) : IServiceDetails;

/// <summary>Filters for listing services (<c>?search=&amp;categoryId=&amp;isActive=</c>); combined with the page parameters.</summary>
public sealed class ServiceSearchRequest
{
    public const int SearchMaxLength = 100;

    /// <summary>Part of the name, ignoring Arabic spelling variants, accents and case.</summary>
    public string? Search { get; init; }

    public Guid? CategoryId { get; init; }

    /// <summary>Only active (<c>true</c>) or only inactive (<c>false</c>) services; all when omitted.</summary>
    public bool? IsActive { get; init; }
}

/// <param name="Version">Send it back when updating the service.</param>
public sealed record ServiceResponse(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Name,
    decimal DefaultPrice,
    int EstimatedDurationMinutes,
    bool IsActive,
    string Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);
