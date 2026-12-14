using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Directory;

/// <summary>
/// The homepage's champion overview. It reads the same cached
/// <see cref="IChampionSummariesQueryService.GetAllSummariesAsync"/> entry as an unqualified
/// <c>GET /champions</c>, so the teaser and the directory never disagree and nothing is aggregated
/// twice.
/// </summary>
/// <remarks>
/// The volume chip is the lifetime total over every patch, while the teaser stays on the served
/// patch, since a tier is a percentile within one patch: hence two calls.
/// </remarks>
public sealed class ChampionOverviewQueryService(
    IChampionSummariesQueryService summariesQueryService,
    IChampionReadCache cache)
{
    /// <summary>
    /// The served patch's true games-analyzed total plus the <paramref name="limit"/> strongest rows,
    /// tier then games. No patch or elo parameter: the homepage reads what an unqualified
    /// <c>GET /champions</c> reads.
    /// </summary>
    /// <param name="limit">Row count for <see cref="ChampionOverviewReadModel.TopRows"/>; caller clamps to a sane range.</param>
    /// <param name="ct">Cancellation token.</param>
    public Task<ChampionOverviewReadModel> GetOverviewAsync(int limit, CancellationToken ct)
        // A cheap sort and trim on top of the cached summaries, still pointless to repeat per visitor
        // between two aggregation cycles.
        => cache.GetOrComputeAsync(
            $"champions:overview:{limit}",
            token => ComputeOverviewAsync(limit, token),
            ct);

    private async Task<ChampionOverviewReadModel> ComputeOverviewAsync(int limit, CancellationToken ct)
    {
        // Truemains, always: the homepage has no population toggle, and the teaser must agree with the chip
        // beside it, which counts main games.
        var result = await summariesQueryService.GetAllSummariesAsync(
            patch: null, eloBracket: null, truemainsOnly: true, ct);

        var gamesAnalyzed = await summariesQueryService.GetTotalGamesAsync(ct);

        // Tier, then games. Win rate as the second key would float micro-sample rows to the top, against
        // the teaser's honest-sample promise; the most-played S-tiers read as the meta.
        var topRows = result.Summaries
            .OrderBy(summary => ChampionTierCalculator.TierRank(summary.Tier))
            .ThenByDescending(summary => summary.Games)
            .Take(limit)
            .Select(summary => new ChampionOverviewRowReadModel
            {
                ChampionId = summary.ChampionId,
                Position = summary.Position,
                Tier = summary.Tier,
                Games = summary.Games,
                WinRate = summary.WinRate,
                PickRate = summary.PickRate,
                BanRate = summary.BanRate,
            })
            .ToList();

        return new ChampionOverviewReadModel
        {
            PatchVersion = result.PatchVersion,
            GamesAnalyzed = gamesAnalyzed,
            TopRows = topRows,
        };
    }
}
