namespace TrueMain.Services;

/// <summary>
/// One page of a listing as the client asked for it: a 1-based <see cref="Page"/> of
/// <see cref="PageSize"/> rows, either of which may be missing or out of range.
/// <see cref="Normalize"/> resolves them against the listing's own default and cap, so every
/// listing answers an odd request the same way.
/// </summary>
public readonly record struct PageRequest(int? Page, int? PageSize)
{
    /// <summary>
    /// The page to serve. A page size that is missing or below 1 takes
    /// <paramref name="defaultSize"/>, one above <paramref name="maxSize"/> is capped; a page
    /// below 1 is the first, and the page is capped so that <see cref="Paging.Skip"/> cannot
    /// overflow.
    /// </summary>
    public Paging Normalize(int defaultSize, int maxSize)
    {
        var size = PageSize is > 0 ? Math.Min(PageSize.Value, maxSize) : defaultSize;
        var page = Math.Clamp(Page ?? 1, 1, int.MaxValue / maxSize);
        return new Paging(page, size);
    }
}

/// <summary>A normalised <see cref="PageRequest"/>: a page of at least 1 and a size within the listing's cap.</summary>
public readonly record struct Paging(int Page, int PageSize)
{
    /// <summary>Rows before this page.</summary>
    public int Skip => (Page - 1) * PageSize;

    /// <summary>Rows on this page.</summary>
    public int Take => PageSize;
}
