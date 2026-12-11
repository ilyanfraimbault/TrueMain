using Ingestor.Options;
using Ingestor.Persistence;
using Ingestor.Processes.Components.Intake;

namespace Ingestor.Processes.Components.Retention;

/// <summary>
/// The candidate-queue half of <c>MatchDataRetentionProcess</c>: pruning stale never-promoted
/// candidates (#487), then bounding the <c>Queued</c> queue itself (#1361, #1535). Runs inside
/// the same retention step, before any match data is touched, and independent of it.
/// </summary>
internal sealed class CandidateQueueMaintenance(
    IDataSessionFactory sessionFactory,
    TimeProvider timeProvider,
    CandidatePruningOptions candidatePruning,
    IntakeOptions intake,
    ILogger logger)
{
    /// <summary>
    /// Prunes first, then settles and demotes. Pruning only ever removes never-promoted
    /// candidates, so it cannot touch the rows sitting in <c>Queued</c> — a queue the claim
    /// drains far slower than discovery fills it — hence the two bounds that follow.
    /// </summary>
    public async Task<(int Pruned, int Demoted)> RunAsync(CancellationToken ct)
    {
        var pruned = await PruneStaleCandidatesAsync(ct);
        var demoted = await SettleQueuedForIngestedAccountsAsync(ct)
                      + await DemoteExcessQueuedCandidatesAsync(ct);
        return (pruned, demoted);
    }

    private async Task<int> PruneStaleCandidatesAsync(CancellationToken ct)
    {
        var options = candidatePruning;
        if (!options.Enabled || options.PruneAfterDays <= 0)
        {
            return 0;
        }

        // TimeProvider, like every other time-dependent decision in the ingestor (#270): a
        // purge cutoff computed from DateTime.UtcNow cannot be frozen by a test.
        var cutoffUtc = timeProvider.GetUtcNow().UtcDateTime - TimeSpan.FromDays(options.PruneAfterDays);

        // The purge already lives on IDataSession.MainCandidates, so it is reached the way the
        // rest of the ingestor reaches candidate writes, instead of new-ing the repository here.
        await using var session = await sessionFactory.CreateAsync(ct);
        var pruned = await session.MainCandidates.PruneStaleNeverPromotedAsync(cutoffUtc, ct);

        if (pruned > 0)
        {
            logger.LogInformation(
                "Candidate pruning removed {PrunedCandidates} stale never-promoted candidate(s) inactive since before {Cutoff:o}.",
                pruned,
                cutoffUtc);
        }

        return pruned;
    }

    /// <summary>
    /// Returns to <c>Scored</c> the <c>Queued</c> rows of accounts already ingested (#1535):
    /// breadth no longer claims those accounts, so the rows would hold a queue place for good.
    /// Bounded like the depth cap below, so a backlog settles over several runs.
    /// </summary>
    private async Task<int> SettleQueuedForIngestedAccountsAsync(CancellationToken ct)
    {
        var options = intake;
        var batchSize = Math.Max(1, options.QueueDepthDemotionBatchSize);

        await using var session = await sessionFactory.CreateAsync(ct);
        var depths = await session.MainCandidates.GetQueuedDepthByPlatformAsync(ct);

        var settled = 0;
        foreach (var platformId in depths.Keys.Order(StringComparer.Ordinal))
        {
            for (var batch = 0; batch < options.MaxDemotionBatchesPerRun; batch++)
            {
                var moved = await session.MainCandidates.SettleQueuedForIngestedAccountsAsync(platformId, batchSize, ct);
                settled += moved;
                if (moved < batchSize)
                {
                    break;
                }
            }
        }

        if (settled > 0)
        {
            logger.LogInformation(
                "Returned {Settled} queued candidate(s) of already-ingested accounts to Scored.", settled);
        }

        return settled;
    }

    /// <summary>
    /// Caps how deep the <c>Queued</c> queue may get on any one platform (#1361), demoting the
    /// lowest-scored excess back to <c>Scored</c>.
    ///
    /// <para>
    /// A demotion is not a rejection: the candidate keeps its row and re-enters the promotion
    /// ranking on the next scoring pass, so this only decides <em>when</em> a candidate is in
    /// the claim's line of sight, never <em>whether</em> it ever will be. Deleting instead
    /// would throw away the only record that the player was seen at all — the same reasoning
    /// as #900's "deactivate, never delete".
    /// </para>
    ///
    /// <para>
    /// Bounded twice over: each statement touches at most
    /// <c>Intake:QueueDepthDemotionBatchSize</c> rows, and a run issues at most
    /// <c>Intake:MaxDemotionBatchesPerRun</c> of them per platform. The first drain of a
    /// backlog therefore spreads across cycles instead of putting a ~700 k-row UPDATE inside
    /// one 300 s command timeout (#988's lesson, applied to the candidate queue).
    /// </para>
    /// </summary>
    private async Task<int> DemoteExcessQueuedCandidatesAsync(CancellationToken ct)
    {
        var options = intake;
        if (options.MaxQueuedPerPlatform <= 0 || options.MaxDemotionBatchesPerRun <= 0)
        {
            return 0;
        }

        await using var session = await sessionFactory.CreateAsync(ct);
        var depths = await session.MainCandidates.GetQueuedDepthByPlatformAsync(ct);

        var demoted = 0;
        foreach (var (platformId, depth) in depths.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var batches = QueueDepthDrain.PlanBatches(depth, options);
            if (batches.Count == 0)
            {
                continue;
            }

            var demotedOnPlatform = 0;
            foreach (var take in batches)
            {
                ct.ThrowIfCancellationRequested();

                var moved = await session.MainCandidates.DemoteLowestScoredQueuedAsync(platformId, take, ct);
                if (moved == 0)
                {
                    break;
                }

                demotedOnPlatform += moved;
            }

            demoted += demotedOnPlatform;
            logger.LogInformation(
                "Queue-depth cap on {Platform}: {Depth} queued candidate(s) against a cap of {Cap}; "
                + "demoted {Demoted} row(s) back to Scored this run, {Remaining} still over the cap.",
                platformId,
                depth,
                options.MaxQueuedPerPlatform,
                demotedOnPlatform,
                Math.Max(0, depth - options.MaxQueuedPerPlatform - demotedOnPlatform));
        }

        return demoted;
    }
}
