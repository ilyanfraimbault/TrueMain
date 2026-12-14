using System.Diagnostics;
using Core.Lol.Ranking;
using Core.Options;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Directory;

public interface IChampionSummariesQueryService
{
    /// <summary>
    /// The directory: one <see cref="ChampionSummaryReadModel"/> per <c>(champion, position)</c> on
    /// the active queue, pinned to one patch (<paramref name="patch"/> when canonical, otherwise the
    /// latest), wrapped with the resolved patch and the true total games. Serves the champions list
    /// and the homepage; builds, runes and patterns go through <c>GET /champions/{id}</c>.
    /// </summary>
    /// <remarks>
    /// <paramref name="eloBracket"/> is a cumulative "X+" threshold (see
    /// <see cref="Core.Lol.Ranking.EloBracket"/>); null or ALL spans every band.
    /// <paramref name="truemainsOnly"/> selects mains of each champion (the default) or every tracked
    /// player with games on it.
    /// </remarks>
    Task<ChampionSummariesResult> GetAllSummariesAsync(
        string? patch, string? eloBracket, bool truemainsOnly, CancellationToken ct);

    /// <summary>
    /// Every aggregated main game on the tracked queue, all patches summed: the homepage's lifetime
    /// volume chip.
    /// </summary>
    /// <remarks>
    /// One <c>SUM</c> over the light per-patch record, which keeps every patch the full aggregates
    /// drop. Cached until the aggregation version moves, so the most-hit page does not scan the
    /// record per request.
    /// </remarks>
    Task<long> GetTotalGamesAsync(CancellationToken ct);

    /// <summary>
    /// The patches with builds to serve, newest first: what the cache warm-up walks. Includes a patch
    /// too thin to be the active one.
    /// </summary>
    Task<IReadOnlyList<string>> GetPatchesNewestFirstAsync(CancellationToken ct);

    /// <summary>
    /// The patch a patch-less directory read serves, through the same cached resolution: the newest
    /// clearing <c>ChampionsList:MinServablePatchLines</c>. Null when nothing has been aggregated.
    /// </summary>
    Task<string?> GetServedPatchAsync(CancellationToken ct);
}

public sealed class ChampionSummariesQueryService(
    TrueMainDbContext db,
    IOptions<MainAnalysisOptions> options,
    IOptions<ChampionsListOptions> championsOptions,
    IOptions<ChampionTierOptions> tierOptions,
    IChampionReadCache cache,
    ILogger<ChampionSummariesQueryService> logger) : IChampionSummariesQueryService
{
    // Every entry here and in ChampionDirectoryPatchResolver is keyed by the aggregation version
    // rather than a clock: they are all folds over champion_aggregate_scopes and cannot change until
    // the aggregation lane writes again. An answer computed on an empty database is harmless too,
    // since the version moves the moment the first fold lands.
    internal const string Surface = "champions-summaries";

    // One SUM over a table that never shrinks and has no index leading with QueueId; keyed by the
    // aggregation version, it is exact until the number moves.
    private const string TotalGamesCacheKey = "champions:summaries:total-games";

    // Every grouped pattern of a patch, against the single response a unit stands for.
    private const int TopBuildsEntrySize = 64;

    // Every scope row of a patch, a fraction of its patterns.
    private const int ScopeGroupsEntrySize = 16;

    private static readonly TimeSpan TopBuildsFailureBackoff = TimeSpan.FromMinutes(1);

    private readonly ChampionDirectoryPatchResolver patchResolver =
        new(db, options, championsOptions, cache, logger);

    public async Task<ChampionSummariesResult> GetAllSummariesAsync(
        string? patch, string? eloBracket, bool truemainsOnly, CancellationToken ct)
    {
        var totalSw = Stopwatch.StartNew();

        // Cumulative "X+" expands to its bands, an exact tier selects itself, null is ALL. Resolved from
        // the raw value: Normalize maps a blank filter and a typo both to null, so resolving after it
        // would hand every typo the whole population under a rank label.
        var normalizedBracket = EloBracket.Normalize(eloBracket);
        var bracketBands = EloBracket.ResolveFilterOrEmpty(eloBracket);
        var bracketKey = bracketBands switch
        {
            null => EloBracket.All,
            { Count: 0 } => EloBracket.InvalidToken,
            _ => normalizedBracket!
        };

        var resolveSw = Stopwatch.StartNew();
        var activePatch = await patchResolver.ResolveActivePatchAsync(patch, ct);
        resolveSw.Stop();
        logger.LogInformation(
            "{Surface} resolve_patch requested={RequestedPatch} active={ActivePatch} elapsed={ElapsedMs}ms",
            Surface, patch ?? "<null>", activePatch ?? "<null>", resolveSw.ElapsedMilliseconds);

        if (string.IsNullOrEmpty(activePatch))
        {
            totalSw.Stop();
            logger.LogInformation(
                "{Surface} total elapsed={ElapsedMs}ms result=empty",
                Surface, totalSw.ElapsedMilliseconds);
            return new ChampionSummariesResult();
        }

        return await GetOrComputeSummariesAsync(
            activePatch, bracketKey, bracketBands, truemainsOnly, totalSw, ct);
    }

    private async Task<ChampionSummariesResult> GetOrComputeSummariesAsync(
        string activePatch,
        string bracketKey,
        IReadOnlyList<string>? bracketBands,
        bool truemainsOnly,
        Stopwatch totalSw,
        CancellationToken ct)
    {
        // The population is part of the key: keying only on (patch, bracket) would serve one under the
        // other's filter.
        var populationKey = truemainsOnly ? "truemains" : "everyone";
        var cacheKey = $"champions:summaries:{activePatch}:{bracketKey}:{populationKey}";

        var computeSw = Stopwatch.StartNew();
        var result = await cache.GetOrComputeAsync(
            cacheKey,
            token => ComputeAllSummariesAsync(activePatch, bracketBands, truemainsOnly, token),
            ct);
        computeSw.Stop();
        totalSw.Stop();
        logger.LogInformation(
            "{Surface} compute elapsed={ComputeMs}ms total={TotalMs}ms count={Count} totalGames={TotalGames}",
            Surface, computeSw.ElapsedMilliseconds, totalSw.ElapsedMilliseconds, result.Summaries.Count, result.TotalGames);
        return result;
    }

    public Task<long> GetTotalGamesAsync(CancellationToken ct)
        => cache.GetOrComputeAsync(TotalGamesCacheKey, ComputeTotalGamesAsync, ct);

    public Task<IReadOnlyList<string>> GetPatchesNewestFirstAsync(CancellationToken ct)
        => patchResolver.GetPatchesNewestFirstAsync(ct);

    public Task<string?> GetServedPatchAsync(CancellationToken ct)
        => patchResolver.ResolveActivePatchAsync(requestedPatch: null, ct);

    private async Task<long> ComputeTotalGamesAsync(CancellationToken ct)
    {
        // No patch clause, which is the point of the figure: the light per-patch record keeps every
        // patch once its full aggregates are purged. Nullable inside the Sum so an empty table maps to
        // 0 instead of failing to materialise.
        var sw = Stopwatch.StartNew();
        var total = await db.ChampionPatchStats
            .AsNoTracking()
            .Where(stat => stat.QueueId == (int)options.Value.QueueId)
            // Mains only: a headline number must not jump because the aggregate holds a second population.
            .Where(stat => stat.IsMain)
            .SumAsync(stat => (long?)stat.Games, ct) ?? 0L;
        sw.Stop();
        logger.LogInformation(
            "{Surface} sql=total_games total={Total} elapsed={ElapsedMs}ms",
            Surface, total, sw.ElapsedMilliseconds);

        return total;
    }

    private async Task<ChampionSummariesResult> ComputeAllSummariesAsync(
        string activePatch,
        IReadOnlyList<string>? bracketBands,
        bool truemainsOnly,
        CancellationToken ct)
    {
        // One group per (champion, position), folded in memory from the patch's scope rows, which every
        // slice of the patch shares. No Position filter yet: the "games analyzed" total must count the
        // position-less groups too, so that filter runs in memory after the total is taken.
        var groupsSw = Stopwatch.StartNew();
        var scopeGroupsOfPatch = await cache.GetOrComputeAsync(
            $"champions:summaries:scope-groups:{activePatch}",
            token => ChampionDirectoryScopeGroups.LoadAsync(db, (int)options.Value.QueueId, activePatch, logger, token),
            ct,
            ScopeGroupsEntrySize,
            TopBuildsFailureBackoff);
        var allGroups = scopeGroupsOfPatch.Resolve(bracketBands, truemainsOnly);
        groupsSw.Stop();
        logger.LogInformation(
            "{Surface} sql=scope_groups groups={Groups} elapsed={ElapsedMs}ms",
            Surface, allGroups.Count, groupsSw.ElapsedMilliseconds);

        // Every matching scope row folds into exactly one group, so this sum is the true total.
        var totalGames = allGroups.Sum(group => (long)group.Games);

        // A blank Position has no lane to score: out of the ranked rows, already counted in totalGames.
        var groups = allGroups.Where(group => group.Position.Trim() != string.Empty).ToList();

        if (groups.Count == 0)
        {
            return new ChampionSummariesResult { PatchVersion = activePatch, TotalGames = totalGames };
        }

        var topBuildsSw = Stopwatch.StartNew();
        // Backed off when it fails: every slice of the patch asks for this one read, and a warm pass
        // would otherwise run the same long scan again for each of them.
        var topBuildsOfPatch = await cache.GetOrComputeAsync(
            $"champions:summaries:top-builds:{activePatch}",
            token => ChampionDirectoryTopBuilds.LoadAsync(db, (int)options.Value.QueueId, activePatch, logger, token),
            ct,
            TopBuildsEntrySize,
            TopBuildsFailureBackoff);
        var topBuilds = topBuildsOfPatch.Resolve(bracketBands, truemainsOnly);
        topBuildsSw.Stop();
        logger.LogInformation(
            "{Surface} load_top_builds buckets={Buckets} elapsed={ElapsedMs}ms",
            Surface, topBuilds.Count, topBuildsSw.ElapsedMilliseconds);

        // Patches older than ban ingestion have no rows: BanRate stays null so the UI shows a gap rather
        // than a fabricated 0%.
        var banScopes = await ChampionBanRateQueries.LoadAsync(db, [activePatch], bracketBands, ct);
        var banScope = banScopes.GetValueOrDefault(activePatch);

        // Denominators come from the aggregated groups (lane totals for PickRate, champion totals for
        // LanePlayRate), equivalent to summing the raw scope rows. PickRate is a share of TrueMain games
        // at the lane, not a meta-wide one, which would need a full match_participants scan. Summed as
        // long: they fan in over every group on the patch.
        var laneTotals = groups
            .GroupBy(group => group.Position, StringComparer.Ordinal)
            .ToDictionary(lane => lane.Key, lane => lane.Sum(group => (long)group.Games), StringComparer.Ordinal);
        var championTotals = groups
            .GroupBy(group => group.ChampionId)
            .ToDictionary(champion => champion.Key, champion => champion.Sum(group => group.Games));

        var summaries = groups
            .Select(group =>
            {
                var championTotal = championTotals.GetValueOrDefault(group.ChampionId);
                var laneTotal = laneTotals.GetValueOrDefault(group.Position, 0L);

                topBuilds.TryGetValue((group.ChampionId, group.Position), out var topBuild);
                return new ChampionSummaryReadModel
                {
                    ChampionId = group.ChampionId,
                    Games = group.Games,
                    Wins = group.Wins,
                    WinRate = RateMath.Rate(group.Wins, group.Games),
                    PickRate = RateMath.Rate(group.Games, laneTotal),
                    LanePlayRate = RateMath.Rate(group.Games, championTotal),
                    TrueMainCount = group.TrueMainCount,
                    BanRate = banScope?.RateFor(group.ChampionId),
                    Position = group.Position,
                    PatchVersion = activePatch,
                    LastUpdatedAtUtc = group.LastUpdatedAtUtc,
                    TopBuild = topBuild,
                };
            })
            // Drop low-sample lines: noise that would fluke to the top of the tier percentiles.
            .Where(summary => summary.Games >= championsOptions.Value.MinSampleGames)
            .OrderByDescending(summary => summary.PickRate)
            .ThenBy(summary => summary.ChampionId)
            .ThenBy(summary => summary.Position, StringComparer.Ordinal)
            .ToList();

        // Keep each champion's dominant lanes, so the directory lists champions rather than every pair
        // ever produced. Before tiering: the tier is a percentile within a lane, and an off-role line is
        // not one of that lane's peers.
        var dominant = ChampionDominantLaneFilter
            .KeepDominantLanes(summaries, championsOptions.Value)
            .ToList();
        logger.LogInformation(
            "{Surface} dominant_lanes kept={Kept} dropped={Dropped} maxLanes={MaxLanes} minSecondaryShare={MinShare}",
            Surface, dominant.Count, summaries.Count - dominant.Count,
            championsOptions.Value.MaxLanesPerChampion, championsOptions.Value.MinSecondaryLanePlayRate);

        // The tier is a lane-relative ranking, so it needs the whole patch's rows; stamped in place, the
        // order unchanged.
        var tiered = ChampionDirectoryTiering.AssignTiers(dominant, tierOptions.Value, logger);

        return new ChampionSummariesResult
        {
            PatchVersion = activePatch,
            TotalGames = totalGames,
            Summaries = tiered,
        };
    }
}
