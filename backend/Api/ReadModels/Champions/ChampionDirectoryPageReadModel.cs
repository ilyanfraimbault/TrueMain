namespace TrueMain.ReadModels.Champions;

/// <summary>
/// One page of the champion directory: the <c>(champion, position)</c> lines the filters
/// keep, in the requested order, with the filtered total for the pager. The resolved patch
/// is carried even on an empty page, so the patch picker still knows what it shows.
/// </summary>
public sealed record ChampionDirectoryPageReadModel
{
    public IReadOnlyList<ChampionSummaryReadModel> Rows { get; init; }
        = Array.Empty<ChampionSummaryReadModel>();

    /// <summary>1-indexed current page.</summary>
    public int Page { get; init; }

    public int PageSize { get; init; }

    /// <summary>Lines the filters keep, across every page.</summary>
    public long Total { get; init; }

    /// <summary>The resolved patch; empty when no aggregate data exists yet.</summary>
    public string PatchVersion { get; init; } = string.Empty;
}
