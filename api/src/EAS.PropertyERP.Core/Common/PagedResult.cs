namespace EAS.PropertyERP.Core.Common;

/// <summary>Paged list shape used by every list endpoint: { items, total, page, pageSize }.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed record PageRequest(int Page = 1, int PageSize = 50)
{
    public const int MaxPageSize = 500;
    public int Skip => (Math.Max(Page, 1) - 1) * Size;
    public int Size => Math.Clamp(PageSize, 1, MaxPageSize);
    public int Number => Math.Max(Page, 1);
}
