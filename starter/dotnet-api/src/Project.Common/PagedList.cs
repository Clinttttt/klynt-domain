using Microsoft.EntityFrameworkCore;

namespace Project.Common;

public sealed record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public bool HasNextPage => (long)Page * PageSize < TotalCount;
    public bool HasPreviousPage => Page > 1;
}

public static class Paging
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;

    public static (int Page, int PageSize, long Offset) Normalize(int? page, int? pageSize)
    {
        int normalizedPage = Math.Max(page ?? 1, 1);
        int normalizedPageSize = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
        return (normalizedPage, normalizedPageSize, (normalizedPage - 1L) * normalizedPageSize);
    }

    public static async Task<PagedList<T>> ToPagedListAsync<T>(
        this IQueryable<T> query, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        (int normalizedPage, int normalizedPageSize, long offset) = Normalize(page, pageSize);
        int totalCount = await query.CountAsync(cancellationToken);
        List<T> items = offset >= totalCount
            ? []
            : await query.Skip((int)offset).Take(normalizedPageSize).ToListAsync(cancellationToken);
        return new PagedList<T>(items, normalizedPage, normalizedPageSize, totalCount);
    }
}
