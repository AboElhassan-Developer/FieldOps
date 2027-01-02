using FieldOps.Modules.Operations.Domain;
using FieldOps.Modules.Operations.Infrastructure.Persistence;
using FieldOps.SharedKernel.Paging;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Results;
using FieldOps.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.Modules.Operations.Application;

/// <summary>
/// The services a company offers (US-12). Services are filtered by tenant automatically, so a service or category
/// of another tenant is reported as not found.
/// </summary>
/// <remarks>
/// New and reactivated services must belong to an active category, and a category with active services cannot be
/// deactivated. Two admins acting at the same moment could still pair an active service with an inactive category,
/// so work orders accept a service only when both are active.
/// </remarks>
public sealed class ServiceCatalogService(OperationsModuleDbContext dbContext)
{
    /// <summary>
    /// Pages through services. With a search term, names starting with the term come first, then other matches;
    /// otherwise, and within each group, services are sorted by name.
    /// </summary>
    public async Task<PagedResult<ServiceResponse>> SearchAsync(
        ServiceSearchRequest filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);

        var services = dbContext.Services.AsNoTracking();

        if (filter.CategoryId is { } categoryId)
        {
            services = services.Where(service => service.CategoryId == categoryId);
        }

        if (filter.IsActive is { } isActive)
        {
            services = services.Where(service => service.IsActive == isActive);
        }

        IOrderedQueryable<Service> ordered;
        if (string.IsNullOrWhiteSpace(filter.Search))
        {
            ordered = services.OrderBy(service => service.Name);
        }
        else
        {
            var name = SearchText.Normalize(filter.Search);
            services = services.Where(service => service.SearchName.Contains(name));
            ordered = services
                .OrderBy(service => service.SearchName.StartsWith(name) ? 0 : 1)
                .ThenBy(service => service.Name);
        }

        var totalCount = await services.CountAsync(cancellationToken);
        var items = await WithCategoryName(ordered
                .ThenBy(service => service.Id)
                .Skip(page.Skip)
                .Take(page.PageSize))
            .ToListAsync(cancellationToken);

        return new PagedResult<ServiceResponse>(
            [.. items.Select(item => ToResponse(item.Service, item.CategoryName))], page.Page, page.PageSize, totalCount);
    }

    public async Task<Result<ServiceResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await WithCategoryName(dbContext.Services.AsNoTracking().Where(service => service.Id == id))
            .SingleOrDefaultAsync(cancellationToken);

        return item is null ? ServiceErrors.NotFound : ToResponse(item.Service, item.CategoryName);
    }

    public async Task<Result<ServiceResponse>> CreateAsync(CreateServiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var category = await FindCategoryAsync(request.CategoryId, cancellationToken);
        if (category is null)
        {
            return ServiceCategoryErrors.UnknownForService;
        }

        if (!category.IsActive)
        {
            return ServiceCategoryErrors.Inactive;
        }

        var service = Service.Create(
            request.CategoryId, request.Name, request.DefaultPrice, request.EstimatedDurationMinutes);
        dbContext.Services.Add(service);

        var saved = await SaveAsync(cancellationToken);
        return saved.IsSuccess ? ToResponse(service, category.Name) : saved.Error;
    }

    /// <summary>
    /// Saves the details only if nobody changed the service since the client read <c>version</c>. A service can move
    /// to another active category; existing work orders keep their copy of the name and price.
    /// </summary>
    public async Task<Result<ServiceResponse>> UpdateAsync(
        Guid id, UpdateServiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!RowVersion.TryParse(request.Version, out var version))
        {
            throw new ArgumentException("The version must be validated before updating.", nameof(request));
        }

        var service = await dbContext.Services.SingleOrDefaultAsync(service => service.Id == id, cancellationToken);
        if (service is null)
        {
            return ServiceErrors.NotFound;
        }

        var category = await FindCategoryAsync(request.CategoryId, cancellationToken);
        if (category is null)
        {
            return ServiceCategoryErrors.UnknownForService;
        }

        if (category.Id != service.CategoryId && !category.IsActive)
        {
            return ServiceCategoryErrors.Inactive;
        }

        // The UPDATE matches the version the client read, not the one just loaded.
        dbContext.Entry(service).Property(entity => entity.Version).OriginalValue = version;
        service.Update(request.CategoryId, request.Name, request.DefaultPrice, request.EstimatedDurationMinutes);

        var saved = await SaveAsync(cancellationToken);
        return saved.IsSuccess ? ToResponse(service, category.Name) : saved.Error;
    }

    /// <summary>Hides the service from new work orders. Repeating the request has no further effect.</summary>
    public async Task<Result> DeactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var service = await dbContext.Services.SingleOrDefaultAsync(service => service.Id == id, cancellationToken);
        if (service is null)
        {
            return ServiceErrors.NotFound;
        }

        service.Deactivate();
        return await SaveAsync(cancellationToken);
    }

    /// <summary>Fails while the service's category is inactive. Repeating the request has no further effect.</summary>
    public async Task<Result> ReactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var service = await dbContext.Services.SingleOrDefaultAsync(service => service.Id == id, cancellationToken);
        if (service is null)
        {
            return ServiceErrors.NotFound;
        }

        var categoryIsActive = await dbContext.ServiceCategories
            .AnyAsync(category => category.Id == service.CategoryId && category.IsActive, cancellationToken);
        if (!categoryIsActive)
        {
            return ServiceCategoryErrors.Inactive;
        }

        service.Reactivate();
        return await SaveAsync(cancellationToken);
    }

    private Task<ServiceCategory?> FindCategoryAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.ServiceCategories.AsNoTracking().SingleOrDefaultAsync(category => category.Id == id, cancellationToken);

    private IQueryable<ServiceWithCategoryName> WithCategoryName(IQueryable<Service> services) =>
        services.Join(
            dbContext.ServiceCategories,
            service => service.CategoryId,
            category => category.Id,
            (service, category) => new ServiceWithCategoryName(service, category.Name));

    // A changed row version is a conflict. A duplicate name in the category, including one saved by a concurrent
    // request, is rejected by the unique index.
    private async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceErrors.ConcurrencyConflict;
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueIndexViolation(exception))
        {
            return ServiceErrors.NameTaken;
        }
    }

    private static ServiceResponse ToResponse(Service service, string categoryName) => new(
        service.Id,
        service.CategoryId,
        categoryName,
        service.Name,
        service.DefaultPrice,
        service.EstimatedDurationMinutes,
        service.IsActive,
        RowVersion.ToText(service.Version),
        service.CreatedAt,
        service.ModifiedAt);

    private sealed record ServiceWithCategoryName(Service Service, string CategoryName);
}

internal static class ServiceErrors
{
    public static readonly Error NotFound = Error.NotFound(
        "service_not_found",
        "The service was not found.");

    public static readonly Error NameTaken = Error.Conflict(
        "service_name_taken",
        "A service with this name already exists in this category. Reactivate it if it is inactive.");

    public static readonly Error ConcurrencyConflict = Error.Conflict(
        "concurrency_conflict",
        "The service was changed by someone else. Reload it and try again.");
}
