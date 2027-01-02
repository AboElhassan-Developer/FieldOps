using FieldOps.Modules.Operations.Domain;
using FieldOps.Modules.Operations.Infrastructure.Persistence;
using FieldOps.SharedKernel.Paging;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Results;
using FieldOps.SharedKernel.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.Modules.Operations.Application;

/// <summary>
/// Service categories (US-12). Categories are filtered by tenant automatically, so a category of another tenant is
/// reported as not found.
/// </summary>
public sealed class ServiceCategoryService(OperationsModuleDbContext dbContext)
{
    /// <summary>
    /// Pages through categories. With a search term, names starting with the term come first, then other matches;
    /// otherwise, and within each group, categories are sorted by name.
    /// </summary>
    public async Task<PagedResult<ServiceCategoryResponse>> SearchAsync(
        ServiceCategorySearchRequest filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);

        var categories = dbContext.ServiceCategories.AsNoTracking();

        if (filter.IsActive is { } isActive)
        {
            categories = categories.Where(category => category.IsActive == isActive);
        }

        IOrderedQueryable<ServiceCategory> ordered;
        if (string.IsNullOrWhiteSpace(filter.Search))
        {
            ordered = categories.OrderBy(category => category.Name);
        }
        else
        {
            var name = SearchText.Normalize(filter.Search);
            categories = categories.Where(category => category.SearchName.Contains(name));
            ordered = categories
                .OrderBy(category => category.SearchName.StartsWith(name) ? 0 : 1)
                .ThenBy(category => category.Name);
        }

        var totalCount = await categories.CountAsync(cancellationToken);
        var items = await ordered
            .ThenBy(category => category.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<ServiceCategoryResponse>(
            [.. items.Select(ToResponse)], page.Page, page.PageSize, totalCount);
    }

    public async Task<Result<ServiceCategoryResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var category = await dbContext.ServiceCategories.AsNoTracking()
            .SingleOrDefaultAsync(category => category.Id == id, cancellationToken);

        return category is null ? ServiceCategoryErrors.NotFound : ToResponse(category);
    }

    public async Task<Result<ServiceCategoryResponse>> CreateAsync(
        CreateServiceCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var category = ServiceCategory.Create(request.Name);
        dbContext.ServiceCategories.Add(category);

        var saved = await SaveAsync(cancellationToken);
        return saved.IsSuccess ? ToResponse(category) : saved.Error;
    }

    /// <summary>Renames the category only if nobody changed it since the client read <c>version</c>.</summary>
    public async Task<Result<ServiceCategoryResponse>> UpdateAsync(
        Guid id, UpdateServiceCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!RowVersion.TryParse(request.Version, out var version))
        {
            throw new ArgumentException("The version must be validated before updating.", nameof(request));
        }

        var category = await dbContext.ServiceCategories
            .SingleOrDefaultAsync(category => category.Id == id, cancellationToken);
        if (category is null)
        {
            return ServiceCategoryErrors.NotFound;
        }

        // The UPDATE matches the version the client read, not the one just loaded.
        dbContext.Entry(category).Property(entity => entity.Version).OriginalValue = version;
        category.Rename(request.Name);

        var saved = await SaveAsync(cancellationToken);
        return saved.IsSuccess ? ToResponse(category) : saved.Error;
    }

    /// <summary>
    /// Fails while the category has active services, so no service offered for new work orders belongs to an inactive
    /// category. Repeating the request has no further effect.
    /// </summary>
    public async Task<Result> DeactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var category = await dbContext.ServiceCategories
            .SingleOrDefaultAsync(category => category.Id == id, cancellationToken);
        if (category is null)
        {
            return ServiceCategoryErrors.NotFound;
        }

        var hasActiveServices = await dbContext.Services
            .AnyAsync(service => service.CategoryId == id && service.IsActive, cancellationToken);
        if (hasActiveServices)
        {
            return ServiceCategoryErrors.HasActiveServices;
        }

        category.Deactivate();
        return await SaveAsync(cancellationToken);
    }

    /// <summary>Repeating the request has no further effect.</summary>
    public async Task<Result> ReactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var category = await dbContext.ServiceCategories
            .SingleOrDefaultAsync(category => category.Id == id, cancellationToken);
        if (category is null)
        {
            return ServiceCategoryErrors.NotFound;
        }

        category.Reactivate();
        return await SaveAsync(cancellationToken);
    }

    // A changed row version is a conflict. A duplicate name, including one saved by a concurrent request, is
    // rejected by the unique index.
    private async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceCategoryErrors.ConcurrencyConflict;
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueIndexViolation(exception))
        {
            return ServiceCategoryErrors.NameTaken;
        }
    }

    private static ServiceCategoryResponse ToResponse(ServiceCategory category) => new(
        category.Id,
        category.Name,
        category.IsActive,
        RowVersion.ToText(category.Version),
        category.CreatedAt,
        category.ModifiedAt);
}

internal static class ServiceCategoryErrors
{
    public static readonly Error NotFound = Error.NotFound(
        "service_category_not_found",
        "The service category was not found.");

    public static readonly Error NameTaken = Error.Conflict(
        "service_category_name_taken",
        "A service category with this name already exists. Reactivate it if it is inactive.");

    public static readonly Error HasActiveServices = Error.Conflict(
        "service_category_has_active_services",
        "Deactivate the services in this category first.");

    public static readonly Error Inactive = Error.Conflict(
        "service_category_inactive",
        "The service category is inactive. Reactivate it first.");

    /// <summary>The category sent with a service does not exist; reported on the <c>categoryId</c> field.</summary>
    public static readonly Error UnknownForService = Error.Validation(
        "service_category_not_found",
        "The service category was not found.",
        new Dictionary<string, string[]> { ["categoryId"] = ["The service category was not found."] });

    public static readonly Error ConcurrencyConflict = Error.Conflict(
        "concurrency_conflict",
        "The service category was changed by someone else. Reload it and try again.");
}

internal static class SqlErrors
{
    // SQL Server: 2601 = duplicate key in a unique index, 2627 = unique constraint violation.
    public static bool IsUniqueIndexViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };
}
