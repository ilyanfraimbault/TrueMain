using Data;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Truemains.Leaderboard;

/// <summary>
/// The identity cells of a page of the leaderboard: the rank-ordered page, and the
/// by-id page the rankings slice. Runs on the caller's context. Which accounts it
/// admits in all is <see cref="LeaderboardPopulation"/>'s to say.
/// </summary>
internal static class LeaderboardEligibility
{
    // A position filter shows every player who plays that position on a main at least this share of
    // the time, not only those whose top position matches: any meaningful flex counts, one-off cameos
    // do not. Shared with MainPositions so the two bars cannot drift.
    public const double MinPositionShare = MainPositions.MinShare;

    public static async Task<List<PageRow>> FetchPageAsync(
        TrueMainDbContext db,
        LeaderboardFilter filter,
        int offset,
        int pageSize,
        CancellationToken ct)
    {
        var (platforms, championFilter, position, minGames, otpOnly) = filter;

        // Ordered and paged on the denormalised riot_accounts."Score" (maintained by RankSnapshotWriter).
        // "Score IS NOT NULL" is the ranked gate and must match LeaderboardPopulation, or pagination drifts
        // from the total.
        FormattableString sql = $"""
            SELECT
                a."Id" AS "Id",
                a."Puuid" AS "Puuid",
                a."GameName" AS "GameName",
                a."TagLine" AS "TagLine",
                a."PlatformId" AS "PlatformId",
                a."ProfileIconId" AS "ProfileIconId",
                a."SummonerLevel" AS "SummonerLevel",
                a."Score" AS "Score"
            FROM riot_accounts a
            WHERE a."PlatformId" = ANY ({platforms})
              AND a."Score" IS NOT NULL
              AND EXISTS (
                  SELECT 1 FROM main_champion_stats m
                  WHERE m."PlatformId" = a."PlatformId"
                    AND m."Puuid" = a."Puuid"
                    AND m."IsMain" = true
                    AND m."IsActive" = true
                    AND m."TotalMatches" >= {minGames}
                    AND ({otpOnly}::bool = false OR m."IsOtp" = true)
                    AND ({championFilter}::int IS NULL OR m."ChampionId" = {championFilter})
                    AND ({position}::text IS NULL OR EXISTS (
                        SELECT 1
                        FROM jsonb_array_elements(m."PositionBreakdown") AS pos
                        WHERE pos->>'Position' = {position}
                          AND (pos->>'Rate')::float8 >= {MinPositionShare}
                    ))
              )
            ORDER BY a."Score" DESC, a."Id"
            LIMIT {pageSize} OFFSET {offset}
            """;

        return await db.Database.SqlQuery<PageRow>(sql).ToListAsync(ct);
    }

    /// <summary>
    /// Identity cells for an already-ordered slice of accounts, for the rankings ordered in memory
    /// (derived at read time, no column to page on): SQL fetches the page by key and C# restores the
    /// caller's order.
    /// </summary>
    public static async Task<List<PageRow>> FetchPageByAccountIdsAsync(
        TrueMainDbContext db,
        Guid[] accountIds,
        CancellationToken ct)
    {
        if (accountIds.Length == 0)
        {
            return [];
        }

        // Re-asserted though the ranking vetted these ids in a separate round trip: an account unranked in
        // between would put a SQL NULL into PageRow's non-nullable int. This turns the race into a dropped
        // row, which the reordering tolerates.
        FormattableString sql = $"""
            SELECT
                a."Id" AS "Id",
                a."Puuid" AS "Puuid",
                a."GameName" AS "GameName",
                a."TagLine" AS "TagLine",
                a."PlatformId" AS "PlatformId",
                a."ProfileIconId" AS "ProfileIconId",
                a."SummonerLevel" AS "SummonerLevel",
                a."Score" AS "Score"
            FROM riot_accounts a
            WHERE a."Id" = ANY ({accountIds})
              AND a."Score" IS NOT NULL
            """;

        var rows = await db.Database.SqlQuery<PageRow>(sql).ToListAsync(ct);
        var byId = rows.ToDictionary(row => row.Id);

        // The ranking order; an id that vanished mid-request is dropped.
        return accountIds
            .Select(id => byId.GetValueOrDefault(id))
            .Where(row => row is not null)
            .Select(row => row!)
            .ToList();
    }

    public sealed record PageRow(
        Guid Id,
        string Puuid,
        string GameName,
        string? TagLine,
        string PlatformId,
        int ProfileIconId,
        int SummonerLevel,
        int Score);
}
