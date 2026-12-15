using Core.Options;
using Data;
using Data.Aggregation;
using Data.Entities;
using Data.Pipeline;
using Ingestor.Options;
using Ingestor.Processes.Components.IncrementalFolds;
using Ingestor.Processes.Summaries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ingestor.Processes;

/// <summary>
/// Incrementally pre-aggregates how tracked players fared beside each teammate and against each enemy,
/// in one pass over a match's seats:
/// <list type="bullet">
/// <item>same-team pairs into <c>champion_synergy_stats</c>, with the marginal rates the synergy metric is
/// measured against in <c>champion_synergy_baseline_stats</c> (<c>SELF</c> and <c>ALLY</c>);</item>
/// <item>opposing pairs into <c>champion_opponent_stats</c>, with <c>champion_opponent_baseline_stats</c>
/// (<c>SELF</c> and <c>ENEMY</c>) — what lets the draft weigh the enemy team beyond the lane opponent.
/// Every enemy is paired, the lane opponent included; the draft read leaves the lane to
/// <c>champion_matchup_stats</c>.</item>
/// </list>
///
/// <para>
/// Both read the same input — the batch's seats on a canonical lane and its <see cref="ChampionCohort"/> —
/// so the batch is loaded once and both sides fold from it. Each match is folded exactly once into
/// additive rows via <c>ON CONFLICT DO UPDATE SET x = x + EXCLUDED.x</c>, so a cycle costs what was
/// ingested since the last run rather than what is retained in total. Rows carry no sample floor; the
/// read side folds them to the requested patch / elo scope and floors the merged total.
/// </para>
///
/// <para>
/// The tracked side is the cohort (a main of the champion they are playing, in a game that is not a
/// remake), because the question is "you play X: who should your friends play, whom do you fear?".
/// The paired side stays everyone: the expected value the metric subtracts is built from a partner
/// drawn near the population mean, so narrowing it would bias every pair. The baselines come from the
/// same fold rather than another aggregate, whose queue gates and retention state would not match.
/// </para>
///
/// <para>
/// Each side keeps its own match flag until #2840 drops one, and a match is folded on the sides whose
/// flag is still false: a match one side folded before the two passes were merged must not be counted
/// twice on it. Both flags are then set in the transaction that writes both sides.
/// </para>
///
/// <para>
/// There is no <see cref="Match.TimelineIngested"/> gate: these aggregates need only participant rows,
/// and gating them would exclude every timeline-less match for no benefit.
/// </para>
/// </summary>
[PipelineStep(JobMode.PairAggregationOnly)]
public sealed class ChampionPairAggregationProcess(
    IOptions<MainAnalysisOptions> analysisOptions,
    IOptions<PairAggregationOptions> options,
    IDbContextFactory<TrueMainDbContext> dbContextFactory,
    TimeProvider timeProvider) : IIngestorProcess
{
    private static readonly AdditiveUpsert<KeyValuePair<ChampionPairKey, PairCounter>> SynergyPairsUpsert =
        ChampionPairFold.PairsUpsert("champion_synergy_stats", "Partner", "elo_bracket");

    private static readonly AdditiveUpsert<KeyValuePair<ChampionPairBaselineKey, PairCounter>> SynergyBaselinesUpsert =
        ChampionPairFold.BaselinesUpsert("champion_synergy_baseline_stats", "elo_bracket");

    private static readonly AdditiveUpsert<KeyValuePair<ChampionPairKey, PairCounter>> OpponentPairsUpsert =
        ChampionPairFold.PairsUpsert("champion_opponent_stats", "Opponent", "EloBracket");

    private static readonly AdditiveUpsert<KeyValuePair<ChampionPairBaselineKey, PairCounter>> OpponentBaselinesUpsert =
        ChampionPairFold.BaselinesUpsert("champion_opponent_baseline_stats", "EloBracket");

    internal static readonly ChampionPairFold Synergy = new(
        m => m.SynergyAggregated,
        // Same team, different lane. Comparing positions rather than identities is what
        // excludes the tracked seat from its own partner list, and it also makes
        // duplicate-position dirty data (the admin data-quality "duplicateChampion" case)
        // degrade to three partners instead of pairing a player with themselves.
        (self, partner) => partner.TeamId == self.TeamId && partner.TeamPosition != self.TeamPosition,
        SynergyBaselineSide.Self,
        SynergyBaselineSide.Ally,
        SynergyPairsUpsert,
        SynergyBaselinesUpsert);

    internal static readonly ChampionPairFold Opponent = new(
        m => m.OpponentAggregated,
        (self, partner) => partner.TeamId != self.TeamId,
        OpponentBaselineSide.Self,
        OpponentBaselineSide.Enemy,
        OpponentPairsUpsert,
        OpponentBaselinesUpsert);

    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        var aggregatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var written = new WrittenRows();

        // IX_matches_synergy_pending and IX_matches_opponent_pending keep the selection a
        // bitmap OR of two index scans over the pending tail.
        var (matches, batches) = await IncrementalMatchFold.RunAsync(
            dbContextFactory,
            (int)analysisOptions.Value.QueueId,
            m => !m.SynergyAggregated || !m.OpponentAggregated,
            options.Value.MatchBatchSize,
            options.Value.MaxMatchesPerRun,
            (db, matchIds, token) => FoldBatchAsync(db, matchIds, aggregatedAtUtc, written, token),
            ct);

        return new PairAggregationSummary(
            matches,
            batches,
            written.SynergyPairs,
            written.SynergyBaselines,
            written.OpponentPairs,
            written.OpponentBaselines);
    }

    private static async Task FoldBatchAsync(
        TrueMainDbContext db,
        List<string> matchIds,
        DateTime aggregatedAtUtc,
        WrittenRows written,
        CancellationToken ct)
    {
        var batch = await PairFoldBatch.LoadAsync(db, matchIds, ct);
        var synergyPending = await Synergy.PendingAsync(db, matchIds, ct);
        var opponentPending = await Opponent.PendingAsync(db, matchIds, ct);

        var synergies = Synergy.Fold(batch, synergyPending.Contains);
        var opponents = Opponent.Fold(batch, opponentPending.Contains);

        await IncrementalMatchFold.CommitBatchAsync(
            db,
            matchIds,
            [Synergy.Flag, Opponent.Flag],
            async token =>
            {
                await Synergy.WriteAsync(db, synergies, aggregatedAtUtc, token);
                await Opponent.WriteAsync(db, opponents, aggregatedAtUtc, token);
            },
            ct);

        written.SynergyPairs += synergies.Pairs.Count;
        written.SynergyBaselines += synergies.Baselines.Count;
        written.OpponentPairs += opponents.Pairs.Count;
        written.OpponentBaselines += opponents.Baselines.Count;
    }

    private sealed class WrittenRows
    {
        public int SynergyPairs;
        public int SynergyBaselines;
        public int OpponentPairs;
        public int OpponentBaselines;
    }
}
