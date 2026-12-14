using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Truemains;

namespace TrueMain.Services.Truemains.Leaderboard;

/// <summary>
/// Primary and secondary lanes from position share across a player's mains, for every surface
/// showing lanes beside a name (leaderboard, search); mirrors <see cref="MainChampionsPolicy"/>
/// so the views cannot drift.
/// </summary>
internal static class MainPositions
{
    /// <summary>
    /// Share of games for a lane to count: the secondary-lane floor here and the leaderboard's
    /// position-filter bar, the same by construction.
    /// </summary>
    public const double MinShare = 0.2d;

    /// <summary>
    /// Derives each player's primary and secondary lane from their mains' position breakdowns. Runs
    /// on the caller's context: concurrent hydration needs its own (a DbContext is not thread-safe).
    /// <paramref name="platformIds"/> filter nothing (a puuid is global) but let the
    /// (PlatformId, Puuid, ChampionId) index seek.
    /// </summary>
    public static async Task<Dictionary<string, LeaderboardPositionsReadModel>> FetchAsync(
        TrueMainDbContext ctx,
        string[] platformIds,
        string[] puuids,
        CancellationToken ct)
    {
        if (puuids.Length == 0)
        {
            return new Dictionary<string, LeaderboardPositionsReadModel>();
        }

        // PositionBreakdown is a JSONB list, so the share aggregation runs in memory over the page's rows.
        var rows = await ctx.MainChampionStats
            .AsNoTracking()
            .Where(m => platformIds.Contains(m.PlatformId) && puuids.Contains(m.Puuid) && m.IsMain && m.IsActive)
            .Select(m => new { m.Puuid, m.PlayRate, m.ChampionMatches, m.PositionBreakdown })
            .ToListAsync(ct);

        var result = new Dictionary<string, LeaderboardPositionsReadModel>(puuids.Length);
        foreach (var group in rows.GroupBy(r => r.Puuid))
        {
            // Same order and cap as ProfileQueryService.FetchMainsAsync before summing shares, or a player
            // flagged IsMain beyond the cap would get lanes the profile never counts.
            var topMains = group
                .OrderByDescending(r => r.PlayRate)
                .ThenByDescending(r => r.ChampionMatches)
                .Take(MainChampionsPolicy.Cap);
            var positions = Compute(topMains.SelectMany(r => r.PositionBreakdown));
            if (positions is not null)
            {
                result[group.Key] = positions;
            }
        }

        return result;
    }

    // Lane games summed across mains, shared over the total. The primary is the top lane; the
    // secondary shows only above the noise floor, so a one-off off-role cameo does not read as a flex.
    private static LeaderboardPositionsReadModel? Compute(IEnumerable<PositionStat> breakdown)
    {
        var positionSums = breakdown
            .Where(p => !string.IsNullOrWhiteSpace(p.Position))
            .GroupBy(p => p.Position)
            .Select(g => new { Position = g.Key, Games = g.Sum(x => x.Games) })
            .Where(p => p.Games > 0)
            // Deterministic tiebreak, or equal lanes would flap between requests.
            .OrderByDescending(p => p.Games)
            .ThenBy(p => p.Position, StringComparer.Ordinal)
            .ToList();

        if (positionSums.Count == 0)
        {
            return null;
        }

        // At least one group survives the Games > 0 filter, so the total is positive.
        var totalGames = positionSums.Sum(p => p.Games);

        var primary = positionSums[0];

        string? secondary = null;
        if (positionSums.Count > 1)
        {
            var candidate = positionSums[1];
            var share = (double)candidate.Games / totalGames;
            if (share >= MinShare)
            {
                secondary = candidate.Position;
            }
        }

        return new LeaderboardPositionsReadModel
        {
            Primary = primary.Position,
            Secondary = secondary,
        };
    }
}
