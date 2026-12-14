using Core.Options;
using Core.Truemains;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Truemains;
using TrueMain.RequestLogging;
using TrueMain.Requests.Truemains;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Services.Truemains.Lookup;

/// <summary>
/// The desktop app's true-main mark on the loading screen and the Game page: up to ten (Riot ID,
/// champion) pairs answered in one round trip.
/// </summary>
/// <remarks>
/// <para>
/// The leaderboard's population: a ranked account on an exposed platform with an
/// <c>IsMain AND IsActive</c> row on the champion past the ranked-games floor, the predicate of
/// <c>LeaderboardEligibility</c>, so nobody carries the mark who cannot be found on
/// <c>/truemains</c>.
/// </para>
/// <para>
/// Matched by Riot ID on the game's platform: puuids are encrypted per API key, so the client's is
/// not ours. Matched as <see cref="TruemainAccountResolver"/> does (lowered, through
/// <c>IX_riot_accounts_game_name_tag_line_lower</c>, most recently active wins), platform first so
/// an EUW Riot ID never lands on a KR account.
/// </para>
/// <para>
/// Every app in a game asks the same question as it loads, so the answer is cached briefly and
/// concurrent misses share a pass; <c>main_champion_stats</c> only moves when main analysis reruns.
/// </para>
/// </remarks>
public sealed class TruemainLookupQueryService(
    TrueMainDbContext db,
    IOptions<TruemainsLeaderboardOptions> leaderboardOptions,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    IMemoryCache cache,
    ILogger<TruemainLookupQueryService> logger)
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private static readonly HashSet<string> ExposedPlatforms =
        new(RegionFilterParser.AllExposedPlatforms(), StringComparer.OrdinalIgnoreCase);

    private static readonly TruemainLookupResponse Empty = new();

    /// <summary>
    /// Which players of one game are true mains of the champion they are on. A player who is not, or is
    /// untracked, is absent from the answer.
    /// </summary>
    public async Task<TruemainLookupResponse> LookupAsync(TruemainLookupRequest request, CancellationToken ct)
    {
        // A platform the leaderboard does not show has no true mains to mark.
        if (request.Pairs.Count == 0 || !ExposedPlatforms.Contains(request.PlatformId))
        {
            return Empty;
        }

        return await cache.GetOrComputeAsync(
            $"truemains:lookup:{request.Key}",
            CacheTtl,
            async token =>
            {
                var response = await QueryAsync(request, token);
                logger.LogInformation(
                    "[truemain-lookup] platform={PlatformId} asked={Asked} found={Found}",
                    LogValue.SingleLine(request.PlatformId), request.Pairs.Count, response.Players.Count);
                return response;
            },
            ct);
    }

    private async Task<TruemainLookupResponse> QueryAsync(TruemainLookupRequest request, CancellationToken ct)
    {
        var platform = request.PlatformId;
        var names = request.Pairs.Select(p => p.GameNameLower).ToArray();
        var tags = request.Pairs.Select(p => p.TagLineLower).ToArray();
        var champions = request.Pairs.Select(p => p.ChampionId).ToArray();
        var minGames = Math.Max(0, leaderboardOptions.Value.MinRankedGames);

        // One account per asked pair (DISTINCT ON its ordinal, the resolver's tiebreak), then eligibility
        // on that account only: an older row of a recycled Riot ID must not lend the holder its mark.
        FormattableString sql = $"""
            WITH asked AS (
                SELECT *
                FROM unnest({names}::text[], {tags}::text[], {champions}::int[])
                     WITH ORDINALITY AS w("GameName", "TagLine", "ChampionId", "Ordinal")
            ),
            resolved AS (
                SELECT DISTINCT ON (w."Ordinal")
                    w."ChampionId" AS "ChampionId",
                    a."Puuid" AS "Puuid",
                    a."PlatformId" AS "PlatformId",
                    a."GameName" AS "GameName",
                    a."TagLine" AS "TagLine",
                    a."Score" AS "Score"
                FROM asked w
                JOIN riot_accounts a
                  ON lower(a."GameName") = w."GameName"
                 AND lower(a."TagLine") = w."TagLine"
                WHERE a."PlatformId" = {platform}
                ORDER BY w."Ordinal", COALESCE(a."LastMatchIngestAtUtc", a."UpdatedAtUtc") DESC, a."Id"
            )
            SELECT
                r."GameName" AS "GameName",
                r."TagLine" AS "TagLine",
                m."ChampionId" AS "ChampionId",
                m."ChampionMatches" AS "ChampionMatches",
                m."TotalMatches" AS "TotalMatches",
                m."PlayRate" AS "PlayRate",
                m."IsOtp" AS "IsOtp",
                m."MasteryPoints" AS "MasteryPoints",
                m."MasteryRank" AS "MasteryRank"
            FROM resolved r
            JOIN main_champion_stats m
              ON m."PlatformId" = r."PlatformId"
             AND m."Puuid" = r."Puuid"
             AND m."ChampionId" = r."ChampionId"
            WHERE r."Score" IS NOT NULL
              AND m."IsMain" = true
              AND m."IsActive" = true
              AND m."TotalMatches" >= {minGames}
            """;

        var rows = await db.Database.SqlQuery<Row>(sql).ToListAsync(ct);
        var floor = mainAnalysisOptions.Value.PlayRateFloor;

        return new TruemainLookupResponse
        {
            Players = rows
                .Select(row => new TruemainLookupEntryReadModel
                {
                    RiotId = $"{row.GameName}#{row.TagLine}",
                    NameTag = $"{row.GameName}-{row.TagLine}",
                    ChampionId = row.ChampionId,
                    ChampionMatches = row.ChampionMatches,
                    TotalMatches = row.TotalMatches,
                    PlayRate = row.PlayRate,
                    IsOtp = row.IsOtp,
                    MasteryPoints = row.MasteryPoints,
                    Dedication = DedicationScore.Compute(
                        new DedicationInputs(row.PlayRate, row.MasteryPoints, row.MasteryRank), floor).Score,
                })
                .OrderBy(entry => entry.RiotId, StringComparer.Ordinal)
                .ToList(),
        };
    }

    private sealed record Row(
        string GameName,
        string TagLine,
        int ChampionId,
        int ChampionMatches,
        int TotalMatches,
        double PlayRate,
        bool IsOtp,
        long? MasteryPoints,
        int? MasteryRank);
}
