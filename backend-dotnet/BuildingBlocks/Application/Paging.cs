namespace TailorFit.BuildingBlocks.Application;

/// <summary>A page request from a query string, clamped to safe bounds (page from 1, size 1 to <see cref="MaxPageSize"/>).</summary>
public sealed record PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    public PageRequest(int? page, int? pageSize)
    {
        PageSize = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
        // Largest page whose Skip, (Page - 1) * PageSize, still fits in an int. Adding 1 here overflowed when PageSize was 1.
        var maxPage = int.MaxValue / PageSize;
        Page = Math.Clamp(page ?? 1, 1, maxPage);
    }

    public int Page { get; }
    public int PageSize { get; }
    public int Skip => (Page - 1) * PageSize;
}

/// <summary>One page of results plus the total number of matches.</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
