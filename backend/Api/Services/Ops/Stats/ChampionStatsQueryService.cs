using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops.Stats;

public interface IChampionStatsQueryService
{
    Task<IReadOnlyList<ChampionStatRow>> GetAsync(
        string? region,
        string? patch,
        string? position,
        int? queue,
        CancellationToken ct);
}

public sealed class ChampionStatsQueryService(TrueMainDbContext db, IMemoryCache cache) : IChampionStatsQueryService
{
    // A flat TTL rather than IChampionReadCache's aggregation version: neither half of this read comes
    // from champion_aggregate_scopes. The games side is champion_game_counts, refreshed on its own
    // cadence, and the mains side moves with main analysis.
    internal static readonly TimeSpan ResponseCacheTtl = TimeSpan.FromMinutes(10);

    // How long a failed computation is not re-run: the operator pages re-ask on every load, and this
    // keeps a retry off each of them while short enough to recover on its own.
    internal static readonly TimeSpan FailureBackoffWindow = TimeSpan.FromMinutes(1);

    public Task<IReadOnlyList<ChampionStatRow>> GetAsync(
        string? region,
        string? patch,
        string? position,
        int? queue,
        CancellationToken ct)
    {
        var normalizedRegion = Trimmed(region);
        var normalizedPatch = Trimmed(patch);
        var normalizedPosition = Trimmed(position);

        // Every one of the four filters, unset ones included, is in the key, so a filtered call never
        // reads or overwrites the unfiltered entry.
        return cache.GetOrComputeAsync(
            BuildCacheKey(normalizedRegion, normalizedPatch, normalizedPosition, queue),
            ResponseCacheTtl,
            token => ComputeAsync(normalizedRegion, normalizedPatch, normalizedPosition, queue, token),
            ct,
            failureBackoff: new ReadBackoff(FailureBackoffWindow));
    }

    private async Task<IReadOnlyList<ChampionStatRow>> ComputeAsync(
        string? normalizedRegion,
        string? normalizedPatch,
        string? normalizedPosition,
        int? queue,
        CancellationToken ct)
    {
        // Two per-champion aggregations folded with a FULL OUTER JOIN, so a champion present in only one
        // source still yields a row. The games side honours region, patch, position and queue; the mains
        // side only region, since main_champion_stats is per account-champion, not per match.
        //
        // The games side reads the champion_game_counts rollup, never match_participants: grouping the
        // participant table on request hits the statement timeout. Every filter is a dimension of the
        // rollup, which follows retention and the lane fix a refresh behind. champion_aggregate_scopes is
        // no substitute: it covers tracked accounts' own games only, not the untracked players in the same
        // matches, and would undercount. An unparseable version is stored as '', which no non-empty patch
        // filter can ask for. A null parameter means "no filter".
        FormattableString sql = $"""
            WITH games AS (
                SELECT c."ChampionId" AS "ChampionId", SUM(c."Games") AS "Games"
                FROM champion_game_counts c
                WHERE ({normalizedRegion}::text IS NULL OR c."PlatformId" = {normalizedRegion})
                  AND ({queue}::int IS NULL OR c."QueueId" = {queue})
                  AND ({normalizedPosition}::text IS NULL OR c."TeamPosition" = {normalizedPosition})
                  AND ({normalizedPatch}::text IS NULL OR c."Patch" = {normalizedPatch})
                GROUP BY c."ChampionId"
            ),
            mains AS (
                SELECT
                    s."ChampionId" AS "ChampionId",
                    -- Active mains only (#900): this column is the operator's view of the same
                    -- pool the coverage signal scores on, so a retired main must not make a
                    -- champion look covered when scarcity still treats it as under-covered.
                    COUNT(*) FILTER (WHERE s."IsMain" AND s."IsActive") AS "Mains",
                    COUNT(*) FILTER (WHERE s."IsOtp") AS "Otps",
                    COUNT(*) FILTER (WHERE s."IsExtendedSample") AS "ExtendedSamples"
                FROM main_champion_stats s
                WHERE ({normalizedRegion}::text IS NULL OR s."PlatformId" = {normalizedRegion})
                GROUP BY s."ChampionId"
            )
            SELECT
                COALESCE(g."ChampionId", mn."ChampionId") AS "ChampionId",
                COALESCE(g."Games", 0)::bigint AS "Games",
                COALESCE(mn."Mains", 0)::int AS "Mains",
                COALESCE(mn."Otps", 0)::int AS "Otps",
                COALESCE(mn."ExtendedSamples", 0)::int AS "ExtendedSamples"
            FROM games g
            FULL OUTER JOIN mains mn ON mn."ChampionId" = g."ChampionId"
            ORDER BY "Games" DESC, "ChampionId"
            """;

        var rows = await db.Database.SqlQuery<ChampionStatRowResult>(sql).ToListAsync(ct);

        return rows
            .Select(row => new ChampionStatRow
            {
                ChampionId = row.ChampionId,
                Games = row.Games,
                Mains = row.Mains,
                Otps = row.Otps,
                ExtendedSamples = row.ExtendedSamples
            })
            .ToList();
    }

    /// <summary>
    /// Cache key for the (region, patch, position, queue) filter tuple. Every slot is rendered,
    /// "unset" included, and each string slot is backslash-escaped before joining, so no two filter
    /// combinations can collide (region "A:B" + patch "C" against region "A" + patch "B:C").
    /// </summary>
    internal static string BuildCacheKey(string? region, string? patch, string? position, int? queue)
        => $"ops:champion-stats:{EscapeKeySegment(region)}:{EscapeKeySegment(patch)}:{EscapeKeySegment(position)}:{queue?.ToString() ?? "_"}";

    /// <summary>
    /// Escapes <c>\</c> and <c>:</c> so a filter value cannot spoof the delimiter; the "unset"
    /// placeholder (<c>_</c>) contains neither.
    /// </summary>
    private static string EscapeKeySegment(string? value)
        => value is null ? "_" : value.Replace("\\", "\\\\").Replace(":", "\\:");

    private static string? Trimmed(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record ChampionStatRowResult(
        int ChampionId,
        long Games,
        int Mains,
        int Otps,
        int ExtendedSamples);
}
