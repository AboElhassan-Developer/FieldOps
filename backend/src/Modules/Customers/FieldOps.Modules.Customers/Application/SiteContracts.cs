namespace FieldOps.Modules.Customers.Application;

/// <summary>Site details accepted by create and update.</summary>
public interface ISiteDetails
{
    /// <summary>A short name the customer uses, e.g. "Home" or "Main office".</summary>
    string Label { get; }

    string AddressLine { get; }

    string Area { get; }

    string City { get; }

    /// <summary>Optional: floor, gate code, landmarks or a map link.</summary>
    string? AccessNotes { get; }
}

public sealed record CreateSiteRequest(
    string Label,
    string AddressLine,
    string Area,
    string City,
    string? AccessNotes) : ISiteDetails;

/// <param name="Version">The <c>version</c> of the site as last read; a newer version on the server is a conflict.</param>
public sealed record UpdateSiteRequest(
    string Label,
    string AddressLine,
    string Area,
    string City,
    string? AccessNotes,
    string Version) : ISiteDetails;

/// <param name="IsDefault">At most one active site per customer is the default.</param>
/// <param name="Version">Send it back when updating the site.</param>
public sealed record SiteResponse(
    Guid Id,
    Guid CustomerId,
    string Label,
    string AddressLine,
    string Area,
    string City,
    string? AccessNotes,
    bool IsDefault,
    bool IsActive,
    string Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);
