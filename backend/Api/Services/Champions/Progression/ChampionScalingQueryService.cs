using Core.Lol.Ranking;
using Data;
using Data.Aggregation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Progression;

/// <summary>
/// Win rate bucketed by game duration for a champion at a position, plus a scaling index (win rate
/// of the longest qualifying bucket minus the shortest). Counts the champion's cohort
/// (<see cref="ChampionCohort"/>), the population of every panel on the page, read from
/// <c>champion_scaling_stats</c>, which <c>ChampionScalingAggregationProcess</c> folds match by
/// match: the read sums the requested patch's rows and floors each bucket on the total.
/// </summary>
public sealed class ChampionScalingQueryService(
    TrueMainDbContext db,
    IOptions<ChampionsListOptions> championsOptions,
    IChampionReadCache cache)
{
    private static readonly string[] BucketLabels = ["<20m", "20-25m", "25-30m", "30-35m", "35m+"];

    public Task<ChampionScalingResponse> GetAsync(ChampionScope scope, CancellationToken ct)
    {
        var position = scope.RequiredPosition;
        var normalizedPatch = scope.Patch;

        // The aggregation version is stamped on the key by the cache itself.
        return cache.GetOrComputeAsync(
            $"champions:scaling:{scope.CacheToken()}",
            token => ComputeAsync(scope.ChampionId, position, normalizedPatch, scope.EloBracket, token),
            ct);
    }

    private async Task<ChampionScalingResponse> ComputeAsync(
        int championId,
        string position,
        string? normalizedPatch,
        string? eloBracket,
        CancellationToken ct)
    {
        // Resolve the elo filter to its bands (null = ALL, every stored band summed).
        var bands = EloBracket.ResolveFilterOrEmpty(eloBracket);

        // Shares the matchup sample floor: a scaling bucket needs enough games for
        // its win rate to mean anything, same threshold the sibling reads use.
        var minGames = championsOptions.Value.MinMatchupGames;

        var stats = db.ChampionScalingStats
            .AsNoTracking()
            .Where(stat => stat.ChampionId == championId && stat.TeamPosition == position);
        if (normalizedPatch is not null)
        {
            stats = stats.Where(stat => stat.Patch == normalizedPatch);
        }

        if (bands is not null)
        {
            stats = stats.Where(stat => bands.Contains(stat.EloBracket));
        }

        // Sum the stored rows per bucket and drop thin buckets on the merged total —
        // one SQL round-trip over a handful of rows.
        var rows = await stats
            .GroupBy(stat => stat.Bucket)
            .Select(g => new { Bucket = g.Key, Games = g.Sum(x => x.Games), Wins = g.Sum(x => x.Wins) })
            .Where(x => x.Games >= minGames)
            .ToListAsync(ct);

        var buckets = rows
            .OrderBy(x => x.Bucket)
            .Select(x => new ChampionScalingBucket
            {
                Bucket = x.Bucket,
                Label = BucketLabels[x.Bucket],
                Games = x.Games,
                WinRate = (double)x.Wins / x.Games
            })
            .ToList();

        // Needs both ends to be meaningful: the win-rate gap from the shortest to
        // the longest qualifying bucket. Positive = the champion scales late.
        double? scalingIndex = buckets.Count >= 2
            ? buckets[^1].WinRate - buckets[0].WinRate
            : null;

        var response = new ChampionScalingResponse
        {
            ChampionId = championId,
            Position = position,
            Patch = normalizedPatch,
            Buckets = buckets,
            ScalingIndex = scalingIndex
        };

        return response;
    }
}
