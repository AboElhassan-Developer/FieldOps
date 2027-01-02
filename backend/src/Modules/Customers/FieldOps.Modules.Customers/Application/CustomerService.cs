using FieldOps.Modules.Customers.Domain;
using FieldOps.Modules.Customers.Infrastructure.Persistence;
using FieldOps.SharedKernel.Paging;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Results;
using FieldOps.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.Modules.Customers.Application;

/// <summary>
/// Customer management and search (US-09, US-11). Customers are filtered by tenant automatically, so a customer
/// of another tenant is reported as not found.
/// </summary>
public sealed class CustomerService(CustomersModuleDbContext dbContext)
{
    /// <summary>
    /// Pages through customers. With a search term, names starting with the term come first, then other matches;
    /// otherwise, and within each group, customers are sorted by name.
    /// </summary>
    public async Task<PagedResult<CustomerSummaryResponse>> SearchAsync(
        CustomerSearchRequest filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);

        var customers = dbContext.Customers.AsNoTracking();

        if (filter.IsActive is { } isActive)
        {
            customers = customers.Where(customer => customer.IsActive == isActive);
        }

        IOrderedQueryable<Customer> ordered;
        if (string.IsNullOrWhiteSpace(filter.Search))
        {
            ordered = customers.OrderBy(customer => customer.Name);
        }
        else
        {
            var name = SearchText.Normalize(filter.Search);
            var digits = PhoneNumbers.ToSearchDigits(filter.Search);

            customers = digits is null
                ? customers.Where(customer => customer.SearchName.Contains(name))
                : customers.Where(customer =>
                    customer.SearchName.Contains(name)
                    || customer.PrimaryPhone.Contains(digits)
                    || (customer.SecondaryPhone != null && customer.SecondaryPhone.Contains(digits)));

            ordered = customers
                .OrderBy(customer => customer.SearchName.StartsWith(name) ? 0 : 1)
                .ThenBy(customer => customer.Name);
        }

        var totalCount = await customers.CountAsync(cancellationToken);
        var items = await ordered
            .ThenBy(customer => customer.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(customer => new CustomerSummaryResponse(
                customer.Id,
                customer.Type,
                customer.Name,
                customer.PrimaryPhone,
                customer.SecondaryPhone,
                customer.IsActive))
            .ToListAsync(cancellationToken);

        return new PagedResult<CustomerSummaryResponse>(items, page.Page, page.PageSize, totalCount);
    }

    public async Task<Result<CustomerResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers.AsNoTracking()
            .SingleOrDefaultAsync(customer => customer.Id == id, cancellationToken);

        return customer is null ? CustomerErrors.NotFound : ToResponse(customer);
    }

    public async Task<CustomerResponse> CreateAsync(CreateCustomerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var customer = Customer.Create(
            request.Type, request.Name, request.PrimaryPhone, request.SecondaryPhone, request.Email);
        dbContext.Customers.Add(customer);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ToResponse(customer);
    }

    /// <summary>Saves the details only if nobody changed the customer since the client read <c>version</c>.</summary>
    public async Task<Result<CustomerResponse>> UpdateAsync(
        Guid id, UpdateCustomerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!RowVersion.TryParse(request.Version, out var version))
        {
            throw new ArgumentException("The version must be validated before updating.", nameof(request));
        }

        var customer = await dbContext.Customers.SingleOrDefaultAsync(customer => customer.Id == id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        // The UPDATE matches the version the client read, not the one just loaded.
        dbContext.Entry(customer).Property(entity => entity.Version).OriginalValue = version;
        customer.Update(request.Type, request.Name, request.PrimaryPhone, request.SecondaryPhone, request.Email);

        var saved = await SaveAsync(cancellationToken);
        return saved.IsSuccess ? ToResponse(customer) : saved.Error;
    }

    /// <summary>Repeating the request has no further effect.</summary>
    public Task<Result> DeactivateAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, customer => customer.Deactivate(), cancellationToken);

    /// <summary>Repeating the request has no further effect.</summary>
    public Task<Result> ReactivateAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, customer => customer.Reactivate(), cancellationToken);

    private async Task<Result> ChangeAsync(Guid id, Action<Customer> change, CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers.SingleOrDefaultAsync(customer => customer.Id == id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        change(customer);
        return await SaveAsync(cancellationToken);
    }

    // Any update checks the row version, so a change made between reading and saving is reported as a conflict.
    private async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return CustomerErrors.ConcurrencyConflict;
        }
    }

    private static CustomerResponse ToResponse(Customer customer) => new(
        customer.Id,
        customer.Type,
        customer.Name,
        customer.PrimaryPhone,
        customer.SecondaryPhone,
        customer.Email,
        customer.IsActive,
        RowVersion.ToText(customer.Version),
        customer.CreatedAt,
        customer.ModifiedAt);
}

internal static class CustomerErrors
{
    public static readonly Error NotFound = Error.NotFound(
        "customer_not_found",
        "The customer was not found.");

    public static readonly Error ConcurrencyConflict = Error.Conflict(
        "concurrency_conflict",
        "The customer was changed by someone else. Reload it and try again.");
}
