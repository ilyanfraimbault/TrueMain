using Data;
using Data.Pipeline;
using Ingestor.Processes.Summaries;
using Microsoft.EntityFrameworkCore;

namespace Ingestor.Processes;

/// <summary>
/// Recomputes <c>champion_game_counts</c> (stored participants per
/// <c>(platform, patch, queue, position, champion)</c>) from the raw rows, so the operator champion stats
/// read a small rollup instead of grouping the whole <c>match_participants</c> table on request.
///
/// <para>
/// <b>A recompute, not an incremental fold</b>, the one deliberate exception to "never a full recompute".
/// The figure is a count of what the raw table holds <em>now</em>: retention deleting a patch must take
/// its games away, and the lane fix moving a participant must move its game. A fold-once counter would
/// keep both, and would need a decrement path in retention and in every participant rewriter. It stays
/// affordable because it is one grouped pass over the retained window with no join beyond the match's row.
/// </para>
///
/// <para>
/// <b>One statement for the whole rollup.</b> Slicing by <c>(queue, patch, platform)</c> bounds nothing:
/// those columns live on <c>matches</c> only, so every slice would scan the participant index again. The
/// table is replaced in one transaction, which a reader sees either before or after, under
/// <see cref="CommandTimeout"/>; slices no stored match belongs to any more vanish with the delete.
/// </para>
///
/// <para>
/// Throttled to <see cref="RunInterval"/>, measured from the last run that did its work. It runs after
/// <see cref="MatchDataRetentionProcess"/> so the count it stores is the one retention leaves.
/// </para>
/// </summary>
[PipelineStep(JobMode.ChampionGameCountRefreshOnly)]
public sealed class ChampionGameCountRefreshProcess(
    IDbContextFactory<TrueMainDbContext> dbContextFactory,
    TimeProvider timeProvider) : ICadencedProcess
{
    /// <summary>
    /// How stale the rollup may get; the operator page reads it no finer than the aggregate lane's cadence.
    /// </summary>
    internal static readonly TimeSpan RunInterval = TimeSpan.FromMinutes(30);

    /// <inheritdoc />
    public TimeSpan MinRunInterval => RunInterval;

    /// <summary>
    /// The bound on the single pass. Its duration swings with concurrent load (ingestion writes and autovacuum
    /// compete for the same pages), so it gets more room than the connection's default; a pass that still
    /// overruns fails the run, and the previous rollup stays in place until the next one.
    /// </summary>
    internal static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(15);
    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.Database.SetCommandTimeout(CommandTimeout);

        var previousSlices = await LoadSlicesAsync(db, ct);

        int rows;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.ChampionGameCounts.ExecuteDeleteAsync(ct);

            // A null Patch (an unparseable GameVersion) is its own slice, stored under the
            // empty string.
            rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO champion_game_counts
                    ("QueueId", "Patch", "PlatformId", "TeamPosition", "ChampionId", "Games", "RefreshedAtUtc")
                SELECT m."QueueId", COALESCE(m."Patch", ''), m."PlatformId", p."TeamPosition", p."ChampionId", COUNT(*), {nowUtc}
                FROM matches m
                INNER JOIN match_participants p ON p."MatchId" = m."Id"
                GROUP BY m."QueueId", COALESCE(m."Patch", ''), m."PlatformId", p."TeamPosition", p."ChampionId"
                """, ct);

            await transaction.CommitAsync(ct);
        }

        var slices = await LoadSlicesAsync(db, ct);
        var removed = previousSlices.Except(slices).Count();
        var games = await db.ChampionGameCounts.AsNoTracking().SumAsync(row => row.Games, ct);

        return new ChampionGameCountRefreshSummary(slices.Count, removed, rows, games);
    }

    private static Task<List<GameCountSlice>> LoadSlicesAsync(TrueMainDbContext db, CancellationToken ct)
        => db.ChampionGameCounts
            .AsNoTracking()
            .Select(row => new GameCountSlice(row.QueueId, row.Patch, row.PlatformId))
            .Distinct()
            .ToListAsync(ct);

    private sealed record GameCountSlice(int QueueId, string Patch, string PlatformId);
}
