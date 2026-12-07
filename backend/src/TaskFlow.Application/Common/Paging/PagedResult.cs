using Microsoft.EntityFrameworkCore;

namespace TaskFlow.Application.Common.Paging;

/// <summary>One page of an ordered list plus the totals a client needs to render paging controls.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNextPage => Page * PageSize < TotalCount;
}

/// <summary>Query-string paging parameters (<c>?page=1&amp;pageSize=20</c>).</summary>
public sealed record PageRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
}

public static class PagingExtensions
{
    /// <summary>
    /// Offset paging over an already-ordered query: one COUNT and one OFFSET/FETCH round trip. Out-of-range values
    /// are rejected (400) rather than silently clamped so clients notice their bug.
    /// </summary>
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> orderedQuery, PageRequest request, CancellationToken ct = default)
    {
        if (request.Page < 1)
        {
            throw ValidationErrors.For(nameof(PageRequest.Page), "Page must be 1 or greater.");
        }

        if (request.PageSize is < 1 or > PageRequest.MaxPageSize)
        {
            throw ValidationErrors.For(nameof(PageRequest.PageSize),
                $"Page size must be between 1 and {PageRequest.MaxPageSize}.");
        }

        var total = await orderedQuery.CountAsync(ct);
        var items = total == 0
            ? []
            : await orderedQuery.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(ct);

        return new PagedResult<T>(items, request.Page, request.PageSize, total);
    }
}
