using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Directory;

/// <summary>
/// Shapes the champion tier list. It owns no SQL and no tiering: every figure and the row's
/// <c>Tier</c> / <c>TierScore</c> come from <see cref="IChampionSummariesQueryService"/>, which
/// already applies the sample floor, the dominant-lane filter, the patch resolution, the caching
/// and the per-position <see cref="ChampionTierCalculator"/> call.
/// </summary>
/// <remarks>
/// This only filters to the requested position and groups rows into S/A/B/C/D. It does not
/// re-run the calculator: the position filter drops whole lanes, so each kept lane's peer set is
/// identical and re-tiering is a no-op, and a second implementation is the only way
/// <c>GET /champions</c> and <c>GET /champions/tierlist</c> could disagree.
/// </remarks>
public sealed class ChampionTierListQueryService(
    IChampionSummariesQueryService summariesQueryService,
    IChampionReadCache cache)
{
    /// <summary>
    /// The tier list of one patch (<paramref name="patch"/> when canonical, otherwise the active one),
    /// grouping <c>(champion, position)</c> rows into S/A/B/C/D by the calculator's pick/ban/win
    /// blend, tiered per position. Always returns a model, possibly with no tiers, so the caller can
    /// render its own empty state.
    /// </summary>
    /// <param name="patch">Requested patch; null resolves to the active patch.</param>
    /// <param name="position">Requested Riot team position; null spans every position.</param>
    /// <param name="eloBracket">
    /// Optional elo filter (per <c>Core.Lol.Ranking.EloBracket</c>): <c>ALL</c>, a bare tier, or a
    /// <c>TIER_PLUS</c> form. Null or <c>ALL</c> tiers over every band.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <param name="truemainsOnly">
    /// Mains of each champion (the default) or every tracked player, forwarded to the summaries query
    /// so a tier and its directory row describe the same games.
    /// </param>
    public Task<ChampionTierListReadModel> GetTierListAsync(
        string? patch,
        string? position,
        string? eloBracket,
        bool truemainsOnly,
        CancellationToken ct)
        => cache.GetOrComputeAsync(
            $"champions:tierlist:{patch ?? "auto"}:{position ?? "all"}:{eloBracket ?? "all"}"
                + $":{(truemainsOnly ? "truemains" : "everyone")}",
            token => ComputeTierListAsync(patch, position, eloBracket, truemainsOnly, token),
            ct);

    private async Task<ChampionTierListReadModel> ComputeTierListAsync(
        string? patch,
        string? position,
        string? eloBracket,
        bool truemainsOnly,
        CancellationToken ct)
    {
        ChampionSummariesResult result =
            await summariesQueryService.GetAllSummariesAsync(patch, eloBracket, truemainsOnly, ct);
        IReadOnlyList<ChampionSummaryReadModel> summaries = result.Summaries;
        if (summaries.Count == 0)
        {
            // The resolved patch, even with zero ranked rows: better than the requested string, which is null
            // when the caller asked for the active patch.
            return new ChampionTierListReadModel { PatchVersion = result.PatchVersion, Position = position };
        }

        // The patch the tiers were actually computed for, which may differ from the requested string.
        string? resolvedPatch = result.PatchVersion;

        IEnumerable<ChampionSummaryReadModel> rows = position is null
            ? summaries
            : summaries.Where(summary => summary.Position == position);

        List<ChampionTierGroupReadModel> tiers = rows
            .GroupBy(summary => summary.Tier, StringComparer.Ordinal)
            .OrderBy(group => Array.IndexOf(ChampionTierCalculator.TierOrder, group.Key))
            .Select(group => new ChampionTierGroupReadModel
            {
                Tier = group.Key,
                // By the bucketing's own score; ChampionId breaks exact ties for a deterministic order.
                Entries = group
                    .OrderByDescending(summary => summary.TierScore)
                    .ThenBy(summary => summary.ChampionId)
                    .Select(summary => new ChampionTierEntryReadModel
                    {
                        ChampionId = summary.ChampionId,
                        Position = summary.Position,
                        Games = summary.Games,
                        WinRate = summary.WinRate,
                        PickRate = summary.PickRate,
                        BanRate = summary.BanRate,
                    })
                    .ToList(),
            })
            .ToList();

        return new ChampionTierListReadModel
        {
            PatchVersion = resolvedPatch,
            Position = position,
            Tiers = tiers,
        };
    }
}
