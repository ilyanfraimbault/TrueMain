using Core.Options;
using Data;
using Data.Aggregation;
using Data.BuildFacts;
using Data.Entities;
using Data.Pipeline;
using Ingestor.Persistence;
using Ingestor.Options;
using Ingestor.Processes.Components.Retention;
using Ingestor.Processes.Summaries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ingestor.Processes;

[PipelineStep(JobMode.MatchDataRetentionOnly)]
public sealed class MatchDataRetentionProcess(
    ILogger<MatchDataRetentionProcess> logger,
    IDbContextFactory<TrueMainDbContext> dbContextFactory,
    IDataSessionFactory sessionFactory,
    TimeProvider timeProvider,
    IOptions<MatchDataRetentionOptions> retentionOptions,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    IOptions<CandidatePruningOptions> candidatePruningOptions,
    IOptions<IntakeOptions> intakeOptions,
    IItemMetadataProvider itemMetadataProvider) : IIngestorProcess
{
    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        // The candidate queue first (#487, #1361) — independent of match retention, so it
        // runs even when there is nothing to delete below.
        var (prunedCandidates, demotedCandidates) = await new CandidateQueueMaintenance(
            sessionFactory, timeProvider, candidatePruningOptions.Value, intakeOptions.Value, logger).RunAsync(ct);

        var retentionPlan = await LoadRetentionPlanAsync(ct);

        // Patch-window pruning of the tracked queue: keep the last N patches per
        // platform, delete older ones. Skipped when nothing is out of window.
        var patchDeletion = retentionPlan.DeletableMatchIds.Count == 0
            ? DeletionResult.Empty
            : await DeleteExpiredMatchDataAsync(retentionPlan.DeletableMatchIds, retentionPlan.QueueId, ct);

        // What outlives the full-match window, truncated (#2368, #2358), on its own two tiers.
        var truncatedPurged = await TruncatedMatchRetention.PurgeAsync(
            dbContextFactory,
            retentionOptions.Value.TruncatedRetainedPatchCount,
            retentionOptions.Value.TruncatedTrackedRetainedPatchCount,
            ct);

        // Drain every queue other than the tracked one. The site only serves ranked
        // solo/duo (all aggregates, the leaderboard and the champion pages are scoped
        // to it), so non-ranked matches have no downstream consumer and otherwise grow
        // unbounded — retention never considered them before (#680).
        var nonRankedDeletion = await DeleteNonRankedMatchDataAsync(retentionPlan.QueueId, ct);

        var deletedMatches = patchDeletion.DeletedMatches + nonRankedDeletion.DeletedMatches;
        var deletedParticipants = patchDeletion.DeletedParticipants + nonRankedDeletion.DeletedParticipants;

        if (deletedMatches > 0 || deletedParticipants > 0 || truncatedPurged > 0)
        {
            logger.LogInformation(
                "Match data retention removed {DeletedMatches} matches and {DeletedParticipants} participants "
                + "({NonRankedMatches} non-ranked), kept {TruncatedSeats} truncated seats and purged {TruncatedPurged} "
                + "while keeping patches {RetainedPatches}.",
                deletedMatches,
                deletedParticipants,
                nonRankedDeletion.DeletedMatches,
                patchDeletion.TruncatedSeats,
                truncatedPurged,
                string.Join(
                    ", ",
                    retentionPlan.RetainedPatchesByPlatform
                        .OrderBy(entry => entry.Key)
                        .Select(entry => $"{entry.Key}=[{string.Join("|", entry.Value.Order())}]")));
        }

        var aggregateDeletion = await AggregateRetention.DeleteExpiredAsync(
            dbContextFactory, retentionOptions.Value.AggregateRetainedPatchCount, logger, ct);

        // The build half of the two-level retention (#1958). Never narrower than the raw
        // match window: the pattern aggregation rebuilds every patch of that window, so a
        // build window inside it would purge patterns the next aggregation run writes back.
        var buildRetainedPatchCount = retentionOptions.Value.BuildAggregateRetainedPatchCount;
        var buildPurge = await BuildAggregateRetention.PurgeOutsideWindowAsync(
            dbContextFactory,
            retentionPlan.QueueId,
            buildRetainedPatchCount <= 0 ? 0 : Math.Max(buildRetainedPatchCount, retentionPlan.RetainedPatchCount),
            timeProvider.GetUtcNow().UtcDateTime,
            logger,
            ct);

        // Prune the legacy dense per-minute snapshot grid down to the canonical marks
        // (#694). Independent of the deletions above.
        var snapshotPrune = await PruneTimelineSnapshotsAsync(retentionPlan.QueueId, ct);

        var vacuumed = await PostPurgeVacuum.RunIfMassDeleteAsync(
            dbContextFactory, deletedParticipants, retentionOptions.Value.VacuumAfterDeletedParticipants, logger, ct);

        return BuildRetentionPayload(
            retentionPlan,
            deletedMatches,
            deletedParticipants,
            nonRankedDeletion.DeletedMatches,
            prunedCandidates,
            demotedCandidates,
            aggregateDeletion,
            buildPurge,
            snapshotPrune,
            vacuumed);
    }

    /// <summary>
    /// Reduces the timeline snapshots of timeline-ingested matches to the
    /// <see cref="TimelineSnapshotMarks.Minutes"/>, deleting every intermediate
    /// minute the dense grid used to store and flagging the match so it is never re-scanned. Batched, one transaction each:
    /// the first run backfills tens of millions of rows across the existing dense grid,
    /// so an unbounded delete would be a lock and WAL hazard — each committed batch frees
    /// space and lets an interrupted run resume. The IX_matches_snapshot_prune_pending
    /// partial index keeps the batch selection cheap and empties as pruning catches up.
    /// </summary>
    private async Task<SnapshotPruneResult> PruneTimelineSnapshotsAsync(int queueId, CancellationToken ct)
    {
        if (!retentionOptions.Value.PruneTimelineSnapshots)
        {
            return SnapshotPruneResult.Empty;
        }

        var batchSize = Math.Max(1, retentionOptions.Value.TimelineSnapshotPruneBatchSize);
        var prunedMatches = 0;
        var deletedSnapshots = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            var batchIds = await db.Matches
                .AsNoTracking()
                .Where(match => match.QueueId == queueId
                    && match.TimelineIngested
                    && !match.TimelineSnapshotsPruned)
                .OrderBy(match => match.Id)
                .Select(match => match.Id)
                .Take(batchSize)
                .ToListAsync(ct);

            if (batchIds.Count == 0)
            {
                break;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            deletedSnapshots += await db.MatchParticipantTimelineSnapshots
                .Where(snapshot => batchIds.Contains(snapshot.MatchId)
                    && !TimelineSnapshotMarks.Minutes.Contains(snapshot.IntervalMinute))
                .ExecuteDeleteAsync(ct);
            prunedMatches += await db.Matches
                .Where(match => batchIds.Contains(match.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(match => match.TimelineSnapshotsPruned, true), ct);
            await transaction.CommitAsync(ct);
        }

        if (prunedMatches > 0)
        {
            logger.LogInformation(
                "Timeline snapshot pruning reduced {PrunedMatches} match(es) to the canonical marks, "
                + "removing {DeletedSnapshots} intermediate-minute snapshot(s).",
                prunedMatches,
                deletedSnapshots);
        }

        return new SnapshotPruneResult(prunedMatches, deletedSnapshots);
    }

    private async Task<RetentionPlan> LoadRetentionPlanAsync(CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var retainedPatchCount = Math.Max(1, retentionOptions.Value.RetainedPatchCount);
        var queueId = (int)mainAnalysisOptions.Value.QueueId;
        var retainedPatchesByPlatform = await RetainedPatchWindow.LoadAsync(db, queueId, retainedPatchCount, ct);
        var deletableMatchIds = retainedPatchesByPlatform.Count == 0
            ? []
            : await FindDeletableMatchIdsAsync(db, queueId, retainedPatchesByPlatform, ct);

        return new RetentionPlan(retainedPatchCount, queueId, retainedPatchesByPlatform, deletableMatchIds);
    }

    private static async Task<List<string>> FindDeletableMatchIdsAsync(
        TrueMainDbContext db,
        int queueId,
        IReadOnlyDictionary<string, HashSet<string>> retainedPatchesByPlatform,
        CancellationToken ct)
    {
        var deletableMatchIds = new List<string>();

        foreach (var (platformId, retainedPatches) in retainedPatchesByPlatform.OrderBy(entry => entry.Key))
        {
            var platformQuery = db.Matches
                .AsNoTracking()
                .Where(match => match.QueueId == queueId && match.PlatformId == platformId);

            foreach (var retainedPatch in retainedPatches)
            {
                // matches."Patch" is the stored generated major.minor of GameVersion
                // (#1368), so the live window is an indexed equality instead of the
                // pair of unindexable predicates this used to be
                // (GameVersion <> '16.4' AND GameVersion NOT LIKE '16.4.%'). Same
                // answer, including for a match whose version does not parse: its
                // Patch is NULL, and EF's null semantics keep it deletable exactly as
                // the two string comparisons did.
                platformQuery = platformQuery.Where(match => match.Patch != retainedPatch);
            }

            deletableMatchIds.AddRange(await platformQuery
                .Select(match => match.Id)
                .ToListAsync(ct));
        }

        return deletableMatchIds;
    }

    // Delete in bounded batches, one transaction each, mirroring the non-ranked
    // drain: a whole patch dropping out of the window is a patch's worth of matches,
    // and the cascading removal of timeline snapshots / kill positions / jungle
    // clears / perk selections / bans made the previous single-transaction delete
    // blow the command timeout on every run — and its rollback meant retention never
    // reclaimed anything (#988). Each committed batch keeps its progress and lets an
    // interrupted purge resume next run.
    private async Task<DeletionResult> DeleteExpiredMatchDataAsync(
        IReadOnlyCollection<string> deletableMatchIds,
        int queueId,
        CancellationToken ct)
    {
        var batchSize = Math.Max(1, retentionOptions.Value.ExpiredPatchDeleteBatchSize);
        var keepTruncated = retentionOptions.Value.TruncatedRetainedPatchCount > 0;
        var deletedMatches = 0;
        var deletedParticipants = 0;
        var truncatedSeats = 0;
        // Item data down: the truncated seats keep every fact but the items rather than failing the batch.
        Func<string, CancellationToken, Task<IReadOnlyDictionary<int, ItemMetadata>?>> itemMetadata =
            async (gameVersion, token) => (await itemMetadataProvider.GetItemsAsync(gameVersion, token)).Value;

        foreach (var batchIds in deletableMatchIds.Chunk(batchSize))
        {
            ct.ThrowIfCancellationRequested();

            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // Truncated first, in the same transaction (#2368): a match is whole or kept
            // truncated, never lost in between.
            if (keepTruncated)
            {
                truncatedSeats += await TruncatedMatchRetention.WriteAsync(
                    db, batchIds, queueId, itemMetadata, ct);
            }
            // MatchParticipant -> Match is Restrict, so participants must be deleted
            // before the match; the remaining child tables cascade on the match delete.
            deletedParticipants += await db.MatchParticipants
                .Where(participant => batchIds.Contains(participant.MatchId))
                .ExecuteDeleteAsync(ct);
            deletedMatches += await db.Matches
                .Where(match => batchIds.Contains(match.Id))
                .ExecuteDeleteAsync(ct);
            await transaction.CommitAsync(ct);
        }

        return new DeletionResult(deletedMatches, deletedParticipants, truncatedSeats);
    }

    private async Task<DeletionResult> DeleteNonRankedMatchDataAsync(int queueId, CancellationToken ct)
    {
        var batchSize = Math.Max(1, retentionOptions.Value.NonRankedDeleteBatchSize);
        var deletedMatches = 0;
        var deletedParticipants = 0;

        // Delete in bounded batches, one transaction each: the cascading removal of
        // timeline snapshots / kill positions / perk selections / bans makes
        // a single unbounded delete a lock and WAL hazard, especially right after a
        // disk-full incident. Each committed batch frees space and lets an interrupted
        // drain resume next run.
        while (true)
        {
            ct.ThrowIfCancellationRequested();

            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            var batchIds = await db.Matches
                .AsNoTracking()
                .Where(match => match.QueueId != queueId)
                .OrderBy(match => match.Id)
                .Select(match => match.Id)
                .Take(batchSize)
                .ToListAsync(ct);

            if (batchIds.Count == 0)
            {
                break;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // MatchParticipant -> Match is Restrict, so participants must be deleted
            // before the match; the remaining child tables cascade on the match delete.
            deletedParticipants += await db.MatchParticipants
                .Where(participant => batchIds.Contains(participant.MatchId))
                .ExecuteDeleteAsync(ct);
            deletedMatches += await db.Matches
                .Where(match => batchIds.Contains(match.Id))
                .ExecuteDeleteAsync(ct);
            await transaction.CommitAsync(ct);
        }

        return new DeletionResult(deletedMatches, deletedParticipants);
    }

    private static MatchDataRetentionSummary BuildRetentionPayload(
        RetentionPlan retentionPlan,
        int deletedMatches,
        int deletedParticipants,
        int deletedNonRankedMatches,
        int prunedCandidates,
        int demotedQueuedCandidates,
        AggregateRetention.AggregateDeletionResult aggregateDeletion,
        BuildAggregateRetention.BuildPurgeResult buildPurge,
        SnapshotPruneResult snapshotPrune,
        bool vacuumedAfterPurge)
    {
        return new MatchDataRetentionSummary(
            retentionPlan.RetainedPatchCount,
            retentionPlan.QueueId,
            deletedMatches,
            deletedParticipants,
            deletedNonRankedMatches,
            prunedCandidates,
            demotedQueuedCandidates,
            snapshotPrune.PrunedMatches,
            snapshotPrune.DeletedSnapshots,
            aggregateDeletion.DeletedScopes,
            aggregateDeletion.Deleted(PatchPanelFamily.Matchups),
            aggregateDeletion.Deleted(PatchPanelFamily.Synergies),
            buildPurge.PurgedPatches,
            buildPurge.DeletedPatterns,
            retentionPlan.RetainedPatchesByPlatform
                .OrderBy(entry => entry.Key)
                .Select(entry => new RetainedPatchesSummary(entry.Key, entry.Value.Order().ToList()))
                .ToList(),
            vacuumedAfterPurge,
            aggregateDeletion.Deleted(PatchPanelFamily.Opponents),
            aggregateDeletion.Deleted(PatchPanelFamily.Scaling),
            aggregateDeletion.Deleted(PatchPanelFamily.Context),
            aggregateDeletion.Deleted(PatchPanelFamily.Benchmarks));
    }
}
