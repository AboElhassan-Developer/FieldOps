using FluentValidation;

namespace FieldOps.SharedKernel.Paging;

/// <summary>Page parameters accepted by every list endpoint (<c>?page=1&amp;pageSize=20</c>).</summary>
/// <remarks>
/// Bind with <c>[FromQuery] PageRequest pageRequest</c>. A parameter named <c>page</c> would clash with the
/// <c>page</c> query key: model binding would treat it as a prefix and ignore the values.
/// </remarks>
public sealed class PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>1-based page number.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Items per page, at most <see cref="MaxPageSize"/>.</summary>
    public int PageSize { get; init; } = DefaultPageSize;

    public int Skip => (Page - 1) * PageSize;
}

public sealed class PageRequestValidator : AbstractValidator<PageRequest>
{
    public PageRequestValidator()
    {
        RuleFor(request => request.Page).GreaterThanOrEqualTo(1);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PageRequest.MaxPageSize);
    }
}

/// <summary>One page of a list, with the total number of items across all pages.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
