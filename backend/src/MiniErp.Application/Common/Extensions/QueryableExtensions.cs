using System.Linq.Expressions;

namespace MiniErp.Application.Common.Extensions;

public static class QueryableExtensions
{
    public static async Task<PagedResult<T>> ToPagedAsync<T>(this IQueryable<T> query, PagedRequest request, CancellationToken ct)
    {
        var page = Math.Max(1, request.Page);
        var size = Math.Clamp(request.PageSize, 1, 200);
        var total = await query.CountAsync(ct);
        var items = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<T>(items, total, page, size);
    }

    /// <summary>Sắp xếp theo tên cột client gửi lên, chỉ cho phép các cột khai báo sẵn (tránh sort tuỳ ý).</summary>
    public static IQueryable<T> OrderByKey<T>(this IQueryable<T> query, string? sortBy, bool desc,
        IReadOnlyDictionary<string, Expression<Func<T, object>>> columns, string defaultKey)
    {
        var key = sortBy != null && columns.ContainsKey(sortBy) ? sortBy : defaultKey;
        var expr = columns[key];
        return desc ? query.OrderByDescending(expr) : query.OrderBy(expr);
    }
}
