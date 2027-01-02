using FieldOps.Modules.Customers.Domain;
using FieldOps.Modules.Customers.Infrastructure.Persistence;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Results;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.Modules.Customers.Application;

/// <summary>
/// Service locations of a customer (US-10). Every change goes through the <see cref="Customer"/> aggregate, which
/// keeps at most one active default site; a unique index enforces the same rule under concurrent requests.
/// </summary>
public sealed class SiteService(CustomersModuleDbContext dbContext)
{
    /// <summary>All sites of the customer: the default first, then active sites, then by name.</summary>
    public async Task<Result<IReadOnlyList<SiteResponse>>> ListAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (!await dbContext.Customers.AnyAsync(customer => customer.Id == customerId, cancellationToken))
        {
            return CustomerErrors.NotFound;
        }

        var sites = await dbContext.Sites.AsNoTracking()
            .Where(site => site.CustomerId == customerId)
            .OrderByDescending(site => site.IsDefault)
            .ThenByDescending(site => site.IsActive)
            .ThenBy(site => site.Label)
            .ThenBy(site => site.Id)
            .ToListAsync(cancellationToken);

        return sites.Select(ToResponse).ToList();
    }

    public async Task<Result<SiteResponse>> GetAsync(Guid customerId, Guid siteId, CancellationToken cancellationToken)
    {
        var customer = await LoadAsync(customerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        var site = customer.Sites.SingleOrDefault(site => site.Id == siteId);
        return site is null ? SiteErrors.NotFound : ToResponse(site);
    }

    public async Task<Result<SiteResponse>> CreateAsync(
        Guid customerId, CreateSiteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var customer = await LoadAsync(customerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        var site = customer.AddSite(request.Label, request.AddressLine, request.Area, request.City, request.AccessNotes);
        if (site is null)
        {
            return SiteErrors.LimitReached;
        }

        var saved = await SaveAsync(cancellationToken);
        return saved.IsSuccess ? ToResponse(site) : saved.Error;
    }

    /// <summary>Saves the details only if nobody changed the site since the client read <c>version</c>.</summary>
    public async Task<Result<SiteResponse>> UpdateAsync(
        Guid customerId, Guid siteId, UpdateSiteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!RowVersion.TryParse(request.Version, out var version))
        {
            throw new ArgumentException("The version must be validated before updating.", nameof(request));
        }

        return await ChangeAsync(
            customerId,
            siteId,
            (customer, site) =>
            {
                // The UPDATE matches the version the client read, not the one just loaded.
                dbContext.Entry(site).Property(entity => entity.Version).OriginalValue = version;
                customer.UpdateSite(site, request.Label, request.AddressLine, request.Area, request.City, request.AccessNotes);
                return Result.Success();
            },
            cancellationToken);
    }

    public Task<Result<SiteResponse>> SetDefaultAsync(Guid customerId, Guid siteId, CancellationToken cancellationToken) =>
        ChangeAsync(
            customerId,
            siteId,
            (customer, site) => customer.SetDefaultSite(site) ? Result.Success() : SiteErrors.Inactive,
            cancellationToken);

    /// <summary>A deactivated default site loses the default; repeating the request has no further effect.</summary>
    public Task<Result<SiteResponse>> DeactivateAsync(Guid customerId, Guid siteId, CancellationToken cancellationToken) =>
        ChangeAsync(
            customerId,
            siteId,
            (customer, site) =>
            {
                customer.DeactivateSite(site);
                return Result.Success();
            },
            cancellationToken);

    /// <summary>The site becomes the default when the customer has none; repeating the request has no further effect.</summary>
    public Task<Result<SiteResponse>> ReactivateAsync(Guid customerId, Guid siteId, CancellationToken cancellationToken) =>
        ChangeAsync(
            customerId,
            siteId,
            (customer, site) =>
            {
                customer.ReactivateSite(site);
                return Result.Success();
            },
            cancellationToken);

    // Runs in a transaction because moving the default site is saved in two steps (see SaveAsync).
    private Task<Result<SiteResponse>> ChangeAsync(
        Guid customerId, Guid siteId, Func<Customer, Site, Result> change, CancellationToken cancellationToken) =>
        dbContext.ExecuteInTransactionAsync<Result<SiteResponse>>(
            async token =>
            {
                var customer = await LoadAsync(customerId, token);
                if (customer is null)
                {
                    return CustomerErrors.NotFound;
                }

                var site = customer.Sites.SingleOrDefault(site => site.Id == siteId);
                if (site is null)
                {
                    return SiteErrors.NotFound;
                }

                var changed = change(customer, site);
                if (changed.IsFailure)
                {
                    return changed.Error;
                }

                var saved = await SaveAsync(token);
                return saved.IsSuccess ? ToResponse(site) : saved.Error;
            },
            cancellationToken);

    private Task<Customer?> LoadAsync(Guid customerId, CancellationToken cancellationToken) =>
        dbContext.Customers
            .Include(customer => customer.Sites)
            .SingleOrDefaultAsync(customer => customer.Id == customerId, cancellationToken);

    // The filtered unique index allows one default site per customer after every statement, while EF Core orders
    // the updates by key. When the default moves, the old default is therefore cleared in a first save and the new
    // one set in a second; callers that move the default run both in one transaction.
    // A changed row version, or a second default site saved by a concurrent request, is reported as a conflict.
    private async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        var newDefaults = dbContext.ChangeTracker.Entries<Site>()
            .Where(entry => entry.State == EntityState.Modified)
            .Select(entry => entry.Property(site => site.IsDefault))
            .Where(isDefault => isDefault is { IsModified: true, CurrentValue: true })
            .ToList();

        try
        {
            if (newDefaults.Count > 0)
            {
                newDefaults.ForEach(isDefault => isDefault.CurrentValue = false);
                await dbContext.SaveChangesAsync(cancellationToken);
                newDefaults.ForEach(isDefault => isDefault.CurrentValue = true);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return SiteErrors.ConcurrencyConflict;
        }
        catch (DbUpdateException exception) when (IsUniqueIndexViolation(exception))
        {
            return SiteErrors.ConcurrencyConflict;
        }
    }

    // SQL Server: 2601 = duplicate key in a unique index, 2627 = unique constraint violation.
    private static bool IsUniqueIndexViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };

    private static SiteResponse ToResponse(Site site) => new(
        site.Id,
        site.CustomerId,
        site.Label,
        site.AddressLine,
        site.Area,
        site.City,
        site.AccessNotes,
        site.IsDefault,
        site.IsActive,
        RowVersion.ToText(site.Version),
        site.CreatedAt,
        site.ModifiedAt);
}

internal static class SiteErrors
{
    public static readonly Error NotFound = Error.NotFound(
        "site_not_found",
        "The site was not found.");

    public static readonly Error LimitReached = Error.Conflict(
        "site_limit_reached",
        "A customer can have at most 50 sites. Update or reactivate an existing site instead.");

    public static readonly Error Inactive = Error.Conflict(
        "site_inactive",
        "Reactivate the site before making it the default.");

    public static readonly Error ConcurrencyConflict = Error.Conflict(
        "concurrency_conflict",
        "The site was changed by someone else. Reload it and try again.");
}
