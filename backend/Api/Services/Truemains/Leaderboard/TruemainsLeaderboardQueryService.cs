using System.Diagnostics;
using Core.Lol.Map;
using Core.Options;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Truemains;
using TrueMain.RequestLogging;
using TrueMain.Services.Champions.Scopes;
using TrueMain.Services.Personas;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Services.Truemains.Leaderboard;

/// <summary>
/// The column the leaderboard is ranked on.
/// </summary>
public enum LeaderboardSort
{
    /// <summary>Current ranked standing (the materialised <c>riot_accounts."Score"</c>). The default.</summary>
    Rank = 0,

    /// <summary>TrueMain's dedication score for each row's signature champion, computed at read time.</summary>
    Dedication = 1,

    /// <summary>Ranked games on the player's main champions (the row's Games cell).</summary>
    Games = 2,

    /// <summary>KDA on the player's main champions (the row's KDA cell).</summary>
    Kda = 3,

    /// <summary>Ranked win rate of the latest rank snapshot (the row's WR cell).</summary>
    WinRate = 4,
}

/// <summary>
/// Orchestrates one leaderboard request: response cache and coalescing, the
/// ranking phase (<see cref="LeaderboardRanking"/>, over
/// <see cref="LeaderboardPopulation"/>), then the concurrent hydration of the
/// page slice (<see cref="LeaderboardPageHydration"/> and the shared
/// per-row reads) and the per-phase timing log.
/// </summary>
public sealed class TruemainsLeaderboardQueryService(
    TrueMainDbContext db,
    IDbContextFactory<TrueMainDbContext> dbFactory,
    IOptions<TruemainsLeaderboardOptions> options,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    IMemoryCache cache,
    IChampionReadCache readCache,
    ILogger<TruemainsLeaderboardQueryService> logger,
    TimeProvider clock)
{
    internal const string Surface = "truemain-leaderboard";

    private const int DefaultPageSize = 25;
    private const int MaxPageSize = 50;

    // Traffic is mostly unfiltered page 1, and a fresh response costs a ranking read plus the
    // hydration reads, while the numbers only move when the ingestor lands snapshots or matches. A
    // few seconds of staleness buys a large drop in DB load; shared caches get the same window.
    internal static readonly TimeSpan ResponseCacheTtl = TimeSpan.FromSeconds(30);

    // The queue main analysis computes main_champion_stats on, so the games / KDA / win-rate cell
    // agrees with the top-champions cell on the same row.
    internal const int RankedQueueId = (int)LolQueueId.RankedSoloDuo;

    private readonly LeaderboardRanking ranking = new(db, dbFactory, mainAnalysisOptions, readCache);

    /// <summary>
    /// Returns a page of the truemains leaderboard: accounts on the exposed regions with at least
    /// one rank snapshot, optionally narrowed by region, a main champion's dominant role, a champion
    /// and (<paramref name="otpOnly"/>) one-trick status, ranked on <paramref name="sort"/>.
    /// </summary>
    public async Task<LeaderboardResponse> GetAsync(
        PageRequest paging,
        string? region,
        string? position,
        int? championId,
        bool otpOnly,
        LeaderboardSort sort,
        CancellationToken ct)
    {
        var normalizedPosition = LanePositions.Normalize(position);
        var championFilter = championId is > 0 ? championId : null;
        var effective = paging.Normalize(DefaultPageSize, MaxPageSize);

        // Anything but an explicit region falls back to every exposed platform, so the count and the
        // page agree on which accounts are eligible.
        var platforms = (RegionFilterParser.Parse(region)
                         ?? RegionFilterParser.AllExposedPlatforms())
                        .ToArray();

        if (platforms.Length == 0)
        {
            return Empty(effective);
        }

        var minGames = Math.Max(0, options.Value.MinRankedGames);
        var filter = new LeaderboardFilter(platforms, championFilter, normalizedPosition, minGames, otpOnly);

        // The assembled response is cached on the request shape (see ResponseCacheTtl).
        var cacheKey = $"truemains:leaderboard:{filter.Key}:{sort}:{effective.Page}:{effective.PageSize}";

        // Concurrent misses on the same page and filters share one computation: a champion page asks
        // for its mains card on every view, and under load those misses arrive together.
        var shape = new ResponseShape(filter, sort, effective, region);
        return await cache.GetOrComputeAsync(cacheKey, ResponseCacheTtl, token => ComputeResponseAsync(shape, token), ct);
    }

    private async Task<LeaderboardResponse> ComputeResponseAsync(ResponseShape shape, CancellationToken ct)
    {
        var (filter, sort, paging, region) = shape;
        var (platforms, championFilter, normalizedPosition, minGames, otpOnly) = filter;
        var totalSw = Stopwatch.StartNew();

        // Dedication and stat sorts are derived at read time and cannot seek an index, so they read the
        // whole eligible population once and slice the page; the rank sort keeps the Count plus indexed
        // OFFSET on riot_accounts."Score".
        var (rankingResult, countMs) = await TimedAsync(() => sort switch
        {
            LeaderboardSort.Dedication => ranking.RankByDedicationAsync(filter, ct),
            _ when LeaderboardStatLines.Serves(sort) => ranking.RankByStatAsync(filter, sort, RankedQueueId, ct),
            _ => ranking.RankByScoreAsync(filter, paging.Skip, ct),
        });

        var total = rankingResult.Total;
        if (total == 0)
        {
            var empty = Empty(paging);
            // An empty result is cached too: it still pays the Count on every visit, and it is what a
            // replaying client sends. It is also when countMs is worth logging, to diagnose an
            // over-restrictive filter or a misconfigured MinRankedGames.
            totalSw.Stop();
            logger.LogInformation(
                "{Surface} page={Page} pageSize={PageSize} region={Region} position={Position} championId={ChampionId} minGames={MinGames} otpOnly={OtpOnly} sort={Sort} rows=0 total=0 countMs={CountMs:F1} elapsed={ElapsedMs}ms result=empty",
                Surface, paging.Page, paging.PageSize, LogValue.SingleLine(region) ?? "all", LogValue.SingleLine(normalizedPosition) ?? "any",
                championFilter, minGames, otpOnly, sort,
                countMs, totalSw.ElapsedMilliseconds);
            return empty;
        }

        var (pageRows, pageMs) = await TimedAsync(() => rankingResult.OrderedAccountIds is { } orderedIds
            ? LeaderboardEligibility.FetchPageByAccountIdsAsync(db, orderedIds.Skip(paging.Skip).Take(paging.PageSize).ToArray(), ct)
            : LeaderboardEligibility.FetchPageAsync(db, filter, paging.Skip, paging.PageSize, ct));
        if (pageRows.Count == 0)
        {
            // A page past the end: an empty slice with the real total, so the pagination control still
            // resolves to a valid range.
            var pastEnd = new LeaderboardResponse
            {
                Rows = Array.Empty<LeaderboardRowReadModel>(),
                Page = paging.Page,
                PageSize = paging.PageSize,
                Total = total,
            };
            totalSw.Stop();
            logger.LogInformation(
                "{Surface} page={Page} pageSize={PageSize} region={Region} position={Position} championId={ChampionId} minGames={MinGames} otpOnly={OtpOnly} sort={Sort} rows=0 total={Total} countMs={CountMs:F1} pageMs={PageMs:F1} elapsed={ElapsedMs}ms result=past_end",
                Surface, paging.Page, paging.PageSize, LogValue.SingleLine(region) ?? "all", LogValue.SingleLine(normalizedPosition) ?? "any",
                championFilter, minGames, otpOnly, sort,
                total, countMs, pageMs, totalSw.ElapsedMilliseconds);
            return pastEnd;
        }

        var (rows, timings) = await HydratePageAsync(pageRows, filter, paging, ct);

        var response = new LeaderboardResponse
        {
            Rows = rows,
            Page = paging.Page,
            PageSize = paging.PageSize,
            Total = total,
        };

        totalSw.Stop();
        logger.LogInformation(
            "{Surface} page={Page} pageSize={PageSize} region={Region} position={Position} championId={ChampionId} minGames={MinGames} otpOnly={OtpOnly} sort={Sort} rows={Rows} total={Total} countMs={CountMs:F1} pageMs={PageMs:F1} topChampMs={TopChampMs:F1} statsMs={StatsMs:F1} ranksMs={RanksMs:F1} buildsContinuationMs={BuildsContinuationMs:F1} positionsMs={PositionsMs:F1} dedicationMs={DedicationMs:F1} elapsed={ElapsedMs}ms result=miss",
            Surface, paging.Page, paging.PageSize, LogValue.SingleLine(region) ?? "all", normalizedPosition ?? "any", championFilter, minGames, otpOnly, sort,
            rows.Count, total, countMs, pageMs, timings.TopChampMs, timings.StatsMs, timings.RanksMs, timings.BuildsContinuationMs, timings.PositionsMs, timings.DedicationMs, totalSw.ElapsedMilliseconds);

        return response;
    }

    private async Task<(List<LeaderboardRowReadModel> Rows, HydrationTimings Timings)> HydratePageAsync(
        List<LeaderboardEligibility.PageRow> pageRows, LeaderboardFilter filter, Paging paging, CancellationToken ct)
    {
        var (platforms, championFilter, _, _, _) = filter;

        // Batched hydration of the page rows only. Stats and ranks depend only on the page's ids and
        // fire at once; builds need the champions the top-3 read selects, so they chain off it while
        // still overlapping stats and ranks. A DbContext is not thread-safe, so each fetch gets its own.
        // The per-fetch timings overlap and sum to more than the wall clock: they show which round trip
        // dominates, not how long the phase took.
        var puuids = pageRows.Select(r => r.Puuid).ToArray();
        var accountIds = pageRows.Select(r => r.Id).ToArray();
        var accountIdByPuuid = pageRows
            .GroupBy(r => r.Puuid)
            .ToDictionary(g => g.Key, g => g.First().Id);
        // Aggregate scopes are keyed by RiotAccountId, the row by puuid; both are unique, so 1:1.
        var puuidByAccountId = accountIdByPuuid.ToDictionary(kv => kv.Value, kv => kv.Key);

        var statsTask = TimedAsync(() => WithContextAsync(
            ctx => LeaderboardPageHydration.FetchStatsAsync(ctx, RankedQueueId, accountIds, puuidByAccountId, ct), ct));
        var ranksTask = TimedAsync(() => WithContextAsync(
            ctx => LatestRankSnapshots.FetchAsync(ctx, accountIds, ct), ct));
        // The lane derivation itself lives in MainPositions, shared with search.
        var positionsTask = TimedAsync(() => WithContextAsync(
            ctx => MainPositions.FetchAsync(ctx, platforms, puuids, ct), ct));

        // Whatever the sort: the page's accounts only, the same read the profile makes.
        var dedicationTask = TimedAsync(() => WithContextAsync(
            ctx => MainDedication.FetchAsync(
                ctx, accountIds, championFilter, clock.GetUtcNow().UtcDateTime, mainAnalysisOptions.Value.PlayRateFloor, ct),
            ct));

        // The build fetch resolves the page's (account, champion) pairs from the top-3 result.
        // buildsContinuationMs covers the wait on topChampionsTask too, so it is an upper bound.
        var topChampionsTask = TimedAsync(() => WithContextAsync(
            ctx => LeaderboardPageHydration.FetchTopChampionsAsync(ctx, platforms, puuids, ct), ct));
        var buildsTask = TimedAsync(async () =>
        {
            var (topChampions, _) = await topChampionsTask;
            return await WithContextAsync(
                ctx => LeaderboardTopBuilds.FetchAsync(ctx, RankedQueueId, topChampions, accountIdByPuuid, ct), ct);
        });

        var personasTask = WithContextAsync(ctx => PersonaTags.FetchAsync(ctx, accountIds, ct), ct);

        await Task.WhenAll(topChampionsTask, statsTask, ranksTask, buildsTask, positionsTask, dedicationTask, personasTask);

        var (topChampionsByPuuid, topChampMs) = await topChampionsTask;
        var (statsByPuuid, statsMs) = await statsTask;
        var (ranksByAccount, ranksMs) = await ranksTask;
        var (buildsByPuuidChampion, buildsContinuationMs) = await buildsTask;
        var (positionsByPuuid, positionsMs) = await positionsTask;
        var (dedicationByAccount, dedicationMs) = await dedicationTask;
        var personasByAccount = await personasTask;

        var rows = pageRows
            .Select((row, index) => LeaderboardPageHydration.BuildRow(
                rank: paging.Skip + 1 + index,
                row,
                topChampionsByPuuid.GetValueOrDefault(row.Puuid),
                buildsByPuuidChampion,
                statsByPuuid.GetValueOrDefault(row.Puuid),
                ranksByAccount.GetValueOrDefault(row.Id),
                positionsByPuuid.GetValueOrDefault(row.Puuid),
                dedicationByAccount.GetValueOrDefault(row.Id)) with
            {
                Persona = personasByAccount.GetValueOrDefault(row.Id),
            })
            .ToList();

        return (rows, new HydrationTimings(topChampMs, statsMs, ranksMs, buildsContinuationMs, positionsMs, dedicationMs));
    }

    // Runs one hydration fetch on its own short-lived context: the page's
    // fetches run concurrently, and a single DbContext is not thread-safe.
    private async Task<T> WithContextAsync<T>(Func<TrueMainDbContext, Task<T>> fetch, CancellationToken ct)
    {
        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        return await fetch(ctx);
    }

    // Times one fetch for the cache-miss log's per-phase breakdown. Fractional milliseconds: a warm
    // index scan over a page can finish well under 1 ms.
    private static async Task<(T Result, double ElapsedMs)> TimedAsync<T>(Func<Task<T>> query)
    {
        var sw = Stopwatch.StartNew();
        var result = await query();
        sw.Stop();
        return (result, sw.Elapsed.TotalMilliseconds);
    }

    private static LeaderboardResponse Empty(Paging paging) => new()
    {
        Rows = Array.Empty<LeaderboardRowReadModel>(),
        Page = paging.Page,
        PageSize = paging.PageSize,
        Total = 0,
    };

    /// <summary>Per-fetch latency of the page hydration, for the cache-miss log line.</summary>
    private sealed record HydrationTimings(
        double TopChampMs,
        double StatsMs,
        double RanksMs,
        double BuildsContinuationMs,
        double PositionsMs,
        double DedicationMs);

    private sealed record ResponseShape(
        LeaderboardFilter Filter,
        LeaderboardSort Sort,
        Paging Paging,
        string? Region);
}
