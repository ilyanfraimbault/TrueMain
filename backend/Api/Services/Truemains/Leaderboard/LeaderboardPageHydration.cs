using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Services.Truemains.Leaderboard;

/// <summary>
/// The per-page reads that turn a slice of eligible accounts into leaderboard rows, and the
/// projection of one row. Every fetch runs on the caller's context: the query service hydrates
/// concurrently, with a short-lived context per fetch.
/// </summary>
internal static class LeaderboardPageHydration
{
    private const int TopChampionsPerRow = 3;

    public static async Task<Dictionary<string, List<LeaderboardTopChampionReadModel>>> FetchTopChampionsAsync(
        TrueMainDbContext ctx,
        string[] platforms,
        string[] puuids,
        CancellationToken ct)
    {
        if (puuids.Length == 0)
        {
            return new Dictionary<string, List<LeaderboardTopChampionReadModel>>();
        }

        var take = TopChampionsPerRow;
        // ROW_NUMBER keeps the top-3 cap in the database. The platform filter adds nothing to the result
        // (a puuid is global) but lets the (PlatformId, Puuid, ChampionId) index seek, where Puuid alone
        // walks the whole index. The secondary sort matches ProfileQueryService.
        FormattableString sql = $"""
            WITH ranked AS (
                SELECT
                    m."Puuid" AS "Puuid",
                    m."ChampionId" AS "ChampionId",
                    m."ChampionMatches" AS "Games",
                    m."PlayRate" AS "PlayRate",
                    m."IsOtp" AS "IsOtp",
                    ROW_NUMBER() OVER (
                        PARTITION BY m."Puuid"
                        ORDER BY m."PlayRate" DESC, m."ChampionMatches" DESC
                    ) AS rn
                FROM main_champion_stats m
                WHERE m."PlatformId" = ANY ({platforms})
                  AND m."Puuid" = ANY ({puuids})
                  AND m."IsMain" = true
                  AND m."IsActive" = true
            )
            SELECT "Puuid", "ChampionId", "Games", "PlayRate", "IsOtp"
            FROM ranked
            WHERE rn <= {take}
            ORDER BY "Puuid", rn
            """;

        var rows = await ctx.Database.SqlQuery<TopChampionRow>(sql).ToListAsync(ct);

        // PlayRate is stored 0..1, matching the JSON contract: passed through as is.
        return rows
            .GroupBy(r => r.Puuid)
            .ToDictionary(
                g => g.Key,
                g => g.Select(r => new LeaderboardTopChampionReadModel
                {
                    ChampionId = r.ChampionId,
                    Games = r.Games,
                    PlayRate = r.PlayRate,
                    IsOtp = r.IsOtp,
                }).ToList());
    }

    public static async Task<Dictionary<string, StatsRow>> FetchStatsAsync(
        TrueMainDbContext ctx,
        int queueId,
        Guid[] accountIds,
        IReadOnlyDictionary<Guid, string> puuidByAccountId,
        CancellationToken ct)
    {
        if (accountIds.Length == 0)
        {
            return new Dictionary<string, StatsRow>();
        }

        // Summed from champion_aggregate_scopes, not match_participants: retention hard-deletes old
        // participants, which would zero this cell for a player whose recent games aged out, while the
        // scopes of frozen patches persist. Each scope row is one (champion, patch, position, bracket)
        // slice and every match maps to one row, so a straight SUM never double-counts; ALL is never
        // stored. Main champions only, matching the top-champions cell.
        var rows = await ctx.ChampionAggregateScopes
            .AsNoTracking()
            .Where(scope => scope.QueueId == queueId && accountIds.Contains(scope.RiotAccountId))
            // Mains only.
            .Where(scope => scope.IsMain)
            .GroupBy(scope => scope.RiotAccountId)
            .Select(group => new
            {
                RiotAccountId = group.Key,
                Games = group.Sum(scope => scope.Games),
                Wins = group.Sum(scope => scope.Wins),
                Kills = group.Sum(scope => scope.Kills),
                Deaths = group.Sum(scope => scope.Deaths),
                Assists = group.Sum(scope => scope.Assists),
            })
            .ToListAsync(ct);

        var result = new Dictionary<string, StatsRow>(rows.Count);
        foreach (var row in rows)
        {
            if (!puuidByAccountId.TryGetValue(row.RiotAccountId, out var puuid))
            {
                continue;
            }

            result[puuid] = new StatsRow(
                Games: row.Games,
                Wins: row.Wins,
                Losses: row.Games - row.Wins,
                Kda: RateMath.Kda(row.Kills, row.Deaths, row.Assists, row.Games));
        }

        return result;
    }

    /// <summary>
    /// Projects one row from the page's identity cells and the hydration lookups. Every lookup is
    /// optional: a cell the pipeline has not produced yet degrades to empty instead of dropping the row.
    /// </summary>
    public static LeaderboardRowReadModel BuildRow(
        int rank,
        LeaderboardEligibility.PageRow row,
        List<LeaderboardTopChampionReadModel>? topChampions,
        IReadOnlyDictionary<(string Puuid, int ChampionId), LeaderboardTopBuilds.ChampionBuild> buildsByPuuidChampion,
        StatsRow? stats,
        LatestRankSnapshots.Snapshot? latestRank,
        LeaderboardPositionsReadModel? positions,
        DedicationReadModel? dedication)
    {
        // A champion with no aggregated pattern yet gets no build: the ids stay null.
        var topChamps = (topChampions ?? new List<LeaderboardTopChampionReadModel>())
            .Select(champion =>
            {
                var build = buildsByPuuidChampion.GetValueOrDefault((row.Puuid, champion.ChampionId));
                return champion with
                {
                    PrimaryKeystoneId = build.PrimaryKeystoneId,
                    SecondaryStyleId = build.SecondaryStyleId,
                    FirstItemId = build.FirstItemId,
                };
            })
            .ToList();

        // Unexposed platforms are already filtered out; a defensive default.
        var regionSlug = RegionFilterParser.RouteToSlug(row.PlatformId) ?? string.Empty;

        return new LeaderboardRowReadModel
        {
            Rank = rank,
            Identity = new ProfileIdentityReadModel
            {
                GameName = row.GameName,
                TagLine = row.TagLine,
                PlatformId = row.PlatformId,
                ProfileIconId = row.ProfileIconId,
                SummonerLevel = row.SummonerLevel,
            },
            Region = regionSlug,
            Ranked = new LeaderboardRankedReadModel
            {
                Tier = latestRank?.Tier ?? string.Empty,
                Division = latestRank?.Division ?? string.Empty,
                LeaguePoints = latestRank?.LeaguePoints ?? 0,
                Score = row.Score,
            },
            Stats = new LeaderboardStatsReadModel
            {
                Games = stats?.Games ?? 0,
                // WR and W-L come from the latest rank snapshot (the overall ranked split), not the main-champion
                // aggregate, so the cell stays filled when a main's tracked games aged out. Games and KDA stay the
                // main-champion aggregate, so games and W+L can differ.
                Wins = latestRank?.Wins,
                Losses = latestRank?.Losses,
                WinRate = RateMath.WinRate(latestRank?.Wins, latestRank?.Losses),
                Kda = stats?.Kda,
            },
            TopChampions = topChamps,
            Positions = positions,
            Dedication = dedication,
        };
    }

    public sealed record StatsRow(int Games, int Wins, int Losses, double Kda);

    private sealed record TopChampionRow(string Puuid, int ChampionId, int Games, double PlayRate, bool IsOtp);
}
