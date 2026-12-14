using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Truemains;

namespace TrueMain.Services.Truemains.Leaderboard;

/// <summary>
/// The dominant build (first item, keystone, secondary tree) per account and champion on a
/// leaderboard page. Runs on the caller's context: the leaderboard hydrates concurrently.
/// </summary>
internal static class LeaderboardTopBuilds
{
    public static async Task<Dictionary<(string Puuid, int ChampionId), ChampionBuild>> FetchAsync(
        TrueMainDbContext ctx,
        int queueId,
        Dictionary<string, List<LeaderboardTopChampionReadModel>> topChampionsByPuuid,
        Dictionary<string, Guid> accountIdByPuuid,
        CancellationToken ct)
    {
        // The pairs come from the top-3 result, so only champions actually shown get a build. The reverse
        // map recovers the puuid from the scope's RiotAccountId.
        var puuidByAccountId = new Dictionary<Guid, string>(accountIdByPuuid.Count);
        var pairs = new HashSet<(Guid AccountId, int ChampionId)>();
        foreach (var (puuid, champions) in topChampionsByPuuid)
        {
            if (!accountIdByPuuid.TryGetValue(puuid, out var accountId))
            {
                continue;
            }

            puuidByAccountId[accountId] = puuid;
            foreach (var champion in champions)
            {
                pairs.Add((accountId, champion.ChampionId));
            }
        }

        if (pairs.Count == 0)
        {
            return new Dictionary<(string, int), ChampionBuild>();
        }

        var accountIds = pairs.Select(pair => pair.AccountId).Distinct().ToList();
        var championIds = pairs.Select(pair => pair.ChampionId).Distinct().ToList();

        // Three sequential round trips on one context: this join, then the build and rune dimensions.
        // Summed across every patch and position, like the per-player build pages: the dominant build is
        // the one the player commits to over time. The id filters over-select the cross product, so exact
        // pairs are re-checked in memory.
        var grouped = await ctx.ChampionAggregatePatterns
            .AsNoTracking()
            .Join(
                ctx.ChampionAggregateScopes.AsNoTracking()
                    .Where(scope => scope.QueueId == queueId
                        && accountIds.Contains(scope.RiotAccountId)
                        && championIds.Contains(scope.ChampionId))
                    // Mains only: off-main games must not count towards the champion a player is ranked on.
                    .Where(scope => scope.IsMain),
                pattern => pattern.ScopeId,
                scope => scope.Id,
                (pattern, scope) => new
                {
                    scope.RiotAccountId,
                    scope.ChampionId,
                    pattern.BuildId,
                    pattern.RunePageId,
                    pattern.Games,
                })
            .GroupBy(row => new { row.RiotAccountId, row.ChampionId, row.BuildId, row.RunePageId })
            .Select(group => new
            {
                group.Key.RiotAccountId,
                group.Key.ChampionId,
                group.Key.BuildId,
                group.Key.RunePageId,
                Games = group.Sum(row => row.Games),
            })
            .ToListAsync(ct);

        // Each id set was filtered independently in SQL: drop the cross-product leakage.
        var relevant = grouped
            .Where(row => pairs.Contains((row.RiotAccountId, row.ChampionId)))
            .ToList();

        if (relevant.Count == 0)
        {
            return new Dictionary<(string, int), ChampionBuild>();
        }

        var buildIds = relevant.Select(row => row.BuildId).Distinct().ToList();
        var runeIds = relevant.Select(row => row.RunePageId).Distinct().ToList();

        var dimBuilds = await ctx.ChampionDimBuilds.AsNoTracking()
            .Where(dim => buildIds.Contains(dim.Id))
            .ToDictionaryAsync(dim => dim.Id, dim => dim.BuildItem0, ct);
        var dimRunes = await ctx.ChampionDimRunePages.AsNoTracking()
            .Where(dim => runeIds.Contains(dim.Id))
            .ToDictionaryAsync(dim => dim.Id, dim => new RunePageDim(dim.PrimaryKeystoneId, dim.SecondaryStyleId), ct);

        var result = new Dictionary<(string Puuid, int ChampionId), ChampionBuild>(relevant.Count);

        foreach (var accountChampion in relevant.GroupBy(row => (row.RiotAccountId, row.ChampionId)))
        {
            if (!puuidByAccountId.TryGetValue(accountChampion.Key.RiotAccountId, out var puuid))
            {
                continue;
            }

            // Rows whose dimension is missing (transient ingest state) or malformed are dropped, as in
            // ChampionDirectoryTopBuilds.
            var enriched = accountChampion
                .Select(row => new
                {
                    row.Games,
                    FirstItem = dimBuilds.GetValueOrDefault(row.BuildId),
                    Rune = dimRunes.GetValueOrDefault(row.RunePageId),
                })
                .Where(row => row.FirstItem > 0 && row.Rune.PrimaryKeystoneId > 0)
                .ToList();

            if (enriched.Count == 0)
            {
                continue;
            }

            // ChampionDirectoryTopBuilds' tie order (games desc, firstItem, keystone), so the leaderboard cell
            // and the champion page agree.
            var topBucket = enriched
                .GroupBy(row => (FirstItemId: row.FirstItem, KeystoneId: row.Rune.PrimaryKeystoneId))
                .Select(bucket => new
                {
                    FirstItem = bucket.Key.FirstItemId,
                    Keystone = bucket.Key.KeystoneId,
                    Games = bucket.Sum(row => row.Games),
                    Rows = bucket.ToList(),
                })
                .OrderByDescending(bucket => bucket.Games)
                .ThenBy(bucket => bucket.FirstItem)
                .ThenBy(bucket => bucket.Keystone)
                .First();

            var secondaryStyleId = topBucket.Rows
                .GroupBy(row => row.Rune.SecondaryStyleId)
                .OrderByDescending(group => group.Sum(row => row.Games))
                .ThenBy(group => group.Key)
                .First().Key;

            result[(puuid, accountChampion.Key.ChampionId)] = new ChampionBuild(
                PrimaryKeystoneId: topBucket.Keystone,
                SecondaryStyleId: secondaryStyleId,
                FirstItemId: topBucket.FirstItem);
        }

        return result;
    }

    // A value type, so a missing lookup yields all-null ids via GetValueOrDefault: null is the contract
    // for "no aggregated build".
    public readonly record struct ChampionBuild(int? PrimaryKeystoneId, int? SecondaryStyleId, int? FirstItemId);

    private readonly record struct RunePageDim(int PrimaryKeystoneId, int SecondaryStyleId);
}
