using Core.Lol.Ranking;
using Core.Options;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Directory;

public sealed class ChampionTrendQueryService(
    TrueMainDbContext db,
    IOptions<MainAnalysisOptions> options,
    IChampionReadCache cache,
    ILogger<ChampionTrendQueryService> logger)
{
    // The chart reads at a glance: the most recent patches with data, newest end kept. Cross-patch
    // by design: the endpoint takes no patch filter.
    private const int MaxPatches = 5;
    private const string Surface = "champions-trend";

    /// <summary>
    /// The per-patch win-rate and pick-rate series of a champion at one position, over the most
    /// recent patches with data, oldest first. Empty, not null, when the champion has no record, so
    /// the caller renders "not enough data" without a 404.
    /// </summary>
    /// <remarks>
    /// Reads the light per-patch record (<c>champion_patch_stats</c> and the ban pair), the only level
    /// that outlives a patch's full aggregates. The position is the scope's, or the champion's
    /// dominant lane on its latest patch; elo and population select rows as the directory does, so
    /// the banner's moves describe the page's own slice. The scope's patch is not read.
    /// </remarks>
    public Task<ChampionTrendReadModel> GetTrendAsync(ChampionScope scope, CancellationToken ct)
        => cache.GetOrComputeAsync(
            $"champions:trend:{scope.CacheToken()}",
            token => ComputeTrendAsync(
                scope.ChampionId,
                scope.Position,
                EloBracket.ResolveFilterOrEmpty(scope.EloBracket),
                scope.Population == ChampionPopulation.Truemains,
                token),
            ct);

    private async Task<ChampionTrendReadModel> ComputeTrendAsync(
        int championId,
        string? position,
        IReadOnlyList<string>? bracketBands,
        bool truemainsOnly,
        CancellationToken ct)
    {
        // Same queue as ChampionSummariesQueryService, so both read the same population.
        var queueId = (int)options.Value.QueueId;

        // Every positioned row of the champion in one round trip, folded in memory: the set is tiny.
        // Blank positions are the "no lane" sentinel; Trim() mirrors the directory so a whitespace-only
        // position cannot leak a lane the directory hides.
        var champRows = await ForTrend(queueId, bracketBands, truemainsOnly)
            .Where(stat => stat.ChampionId == championId)
            .Where(stat => stat.Position.Trim() != string.Empty)
            .GroupBy(stat => new { stat.Patch, stat.Position })
            .Select(group => new ChampionPatchRow(
                group.Key.Patch,
                group.Key.Position,
                group.Sum(stat => stat.Games),
                group.Sum(stat => stat.Wins)))
            .ToListAsync(ct);

        if (champRows.Count == 0)
        {
            return new ChampionTrendReadModel { ChampionId = championId };
        }

        // One resolver for the query, so a corrupt gameVersion repeated across rows is warned about once.
        var patchSortKeys = new PatchSortKeyResolver(logger, Surface, championId);

        var resolvedPosition = ResolvePosition(champRows, position, patchSortKeys);
        if (string.IsNullOrEmpty(resolvedPosition))
        {
            return new ChampionTrendReadModel { ChampionId = championId };
        }

        // The most recent patches with a row on the resolved lane; re-sorted oldest first below.
        var lanePatches = champRows
            .Where(row => string.Equals(row.Position, resolvedPosition, StringComparison.Ordinal))
            .OrderByDescending(row => patchSortKeys.Resolve(row.Patch))
            .Take(MaxPatches)
            .ToList();

        if (lanePatches.Count == 0)
        {
            return new ChampionTrendReadModel
            {
                ChampionId = championId,
                Position = resolvedPosition,
            };
        }

        var patchesInSeries = lanePatches.Select(row => row.Patch).ToList();
        var laneTotals = await LoadLaneTotalsAsync(queueId, bracketBands, truemainsOnly, resolvedPosition, patchesInSeries, ct);

        // No rank filter reads the stored ALL band, a filter sums its bands: the directory's rule.
        // Patches older than ban ingestion keep a null BanRate, a real gap the chart shows as "no ban
        // history yet" rather than 0%.
        var banScopes = await ChampionBanRateQueries.LoadAsync(db, patchesInSeries, bracketBands, ct);

        var points = lanePatches
            .OrderBy(row => patchSortKeys.Resolve(row.Patch))
            .Select(row =>
            {
                var laneTotal = laneTotals.GetValueOrDefault(row.Patch, 0L);
                return new ChampionTrendPoint
                {
                    Patch = row.Patch,
                    Games = row.Games,
                    WinRate = RateMath.Rate(row.Wins, row.Games),
                    PickRate = RateMath.Rate(row.Games, laneTotal),
                    BanRate = banScopes.GetValueOrDefault(row.Patch)?.RateFor(championId),
                };
            })
            .ToList();

        return new ChampionTrendReadModel
        {
            ChampionId = championId,
            Position = resolvedPosition,
            Points = points,
        };
    }

    private static string ResolvePosition(
        IReadOnlyList<ChampionPatchRow> champRows,
        string? requestedPosition,
        PatchSortKeyResolver patchSortKeys)
    {
        if (!string.IsNullOrWhiteSpace(requestedPosition))
        {
            // Honour the filter even with no rows there: an empty series is the right answer for an
            // off-meta lane.
            return requestedPosition;
        }

        // The champion's most-played position on its latest patch, the slice the detail page lands on.
        var latestPatch = champRows
            .Select(row => row.Patch)
            .OrderByDescending(patchSortKeys.Resolve)
            .First();

        return ChampionAggregateScopeResolver.ResolveDominantPosition(
            champRows
                .Where(row => string.Equals(row.Patch, latestPatch, StringComparison.Ordinal))
                .Select(row => (row.Position, row.Games)));
    }

    /// <summary>
    /// Total TrueMain games on <paramref name="position"/> per patch across every champion: the pick
    /// rate denominators, on the numerators' population and brackets and the definition of
    /// <see cref="ChampionSummaryReadModel.PickRate"/>. Summed as <c>long</c>, fanning in over every
    /// champion.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, long>> LoadLaneTotalsAsync(
        int queueId,
        IReadOnlyList<string>? bracketBands,
        bool truemainsOnly,
        string position,
        IReadOnlyList<string> patches,
        CancellationToken ct)
    {
        var totals = await ForTrend(queueId, bracketBands, truemainsOnly)
            .Where(stat => stat.Position == position && patches.Contains(stat.Patch))
            .GroupBy(stat => stat.Patch)
            .Select(group => new { Patch = group.Key, Games = group.Sum(stat => (long)stat.Games) })
            .ToListAsync(ct);

        return totals.ToDictionary(row => row.Patch, row => row.Games, StringComparer.Ordinal);
    }

    /// <summary>
    /// The light record rows every trend figure reads: the queue, the population (mains only by
    /// default, every tracked player under <c>truemainsOnly: false</c>) and the rank filter. Null
    /// bands are every rank, summed from the per-tier rows; an empty set (a rejected filter) matches
    /// nothing.
    /// </summary>
    private IQueryable<ChampionPatchStat> ForTrend(int queueId, IReadOnlyList<string>? bracketBands, bool truemainsOnly)
    {
        var stats = db.ChampionPatchStats
            .AsNoTracking()
            .Where(stat => stat.QueueId == queueId);
        if (truemainsOnly)
        {
            stats = stats.Where(stat => stat.IsMain);
        }

        return bracketBands is null
            ? stats
            : stats.Where(stat => bracketBands.Contains(stat.EloBracket));
    }

    private sealed record ChampionPatchRow(string Patch, string Position, int Games, int Wins);
}
