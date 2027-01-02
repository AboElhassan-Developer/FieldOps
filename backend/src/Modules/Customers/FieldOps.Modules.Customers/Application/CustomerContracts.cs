using FieldOps.Modules.Customers.Domain;

namespace FieldOps.Modules.Customers.Application;

/// <summary>Customer details accepted by create and update.</summary>
public interface ICustomerDetails
{
    CustomerType Type { get; }

    string Name { get; }

    /// <summary>Required. Spaces, dashes, brackets and Arabic-Indic digits are accepted and removed.</summary>
    string PrimaryPhone { get; }

    string? SecondaryPhone { get; }

    string? Email { get; }
}

public sealed record CreateCustomerRequest(
    CustomerType Type,
    string Name,
    string PrimaryPhone,
    string? SecondaryPhone,
    string? Email) : ICustomerDetails;

/// <param name="Version">The <c>version</c> of the customer as last read; a newer version on the server is a conflict.</param>
public sealed record UpdateCustomerRequest(
    CustomerType Type,
    string Name,
    string PrimaryPhone,
    string? SecondaryPhone,
    string? Email,
    string Version) : ICustomerDetails;

/// <summary>Search filters (<c>?search=&amp;isActive=</c>); combined with the page parameters.</summary>
public sealed class CustomerSearchRequest
{
    public const int SearchMaxLength = 100;

    /// <summary>
    /// Part of the name, ignoring Arabic spelling variants, accents and case; or part of a phone number
    /// (at least 4 digits besides leading zeros), ignoring spaces, dashes and leading zeros.
    /// </summary>
    public string? Search { get; init; }

    /// <summary>Only active (<c>true</c>) or only inactive (<c>false</c>) customers; all when omitted.</summary>
    public bool? IsActive { get; init; }
}

/// <param name="Version">Send it back when updating the customer.</param>
public sealed record CustomerResponse(
    Guid Id,
    CustomerType Type,
    string Name,
    string PrimaryPhone,
    string? SecondaryPhone,
    string? Email,
    bool IsActive,
    string Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

public sealed record CustomerSummaryResponse(
    Guid Id,
    CustomerType Type,
    string Name,
    string PrimaryPhone,
    string? SecondaryPhone,
    bool IsActive);
