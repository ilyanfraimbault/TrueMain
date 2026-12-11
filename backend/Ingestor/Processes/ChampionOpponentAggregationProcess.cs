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
/// Incrementally pre-aggregates how tracked players fared against each enemy champion
/// into <c>champion_opponent_stats</c>, plus the marginal rates that metric is measured
/// against into <c>champion_opponent_baseline_stats</c> (#1713) — what lets the draft
/// weigh the enemy team beyond the lane opponent.
///
/// <para>
/// <see cref="ChampionSynergyAggregationProcess"/>'s design, with enemies where it has
/// teammates: each match folded exactly once (gated by <see cref="Match.OpponentAggregated"/>)
/// into additive rows, the tracked side drawn from the shared
/// <see cref="ChampionCohort"/> and the enemy side left to whoever played, five
/// pairs per tracked seat. Its own flag and process rather than four more lines in the
/// synergy fold: the synergy flag is already set on every retained match, so only a
/// separate gate lets this aggregate drain the retained history without refolding — and
/// double-counting — the synergies.
/// </para>
///
/// <para>
/// Baselines from the same fold: <c>SELF</c> for the tracked seat, <c>ENEMY</c> for each
/// enemy, both counting the tracked player's result. Every enemy is paired, the lane
/// opponent included; the draft read leaves the lane to <c>champion_matchup_stats</c>.
/// </para>
/// </summary>
[PipelineStep(JobMode.OpponentAggregationOnly)]
public sealed class ChampionOpponentAggregationProcess(
    IOptions<MainAnalysisOptions> analysisOptions,
    IOptions<OpponentAggregationOptions> options,
    IDbContextFactory<TrueMainDbContext> dbContextFactory,
    TimeProvider timeProvider) : IIngestorProcess
{
    private static readonly AdditiveUpsert<KeyValuePair<ChampionPairKey, PairCounter>> PairsUpsert =
        ChampionPairFold.PairsUpsert("champion_opponent_stats", "Opponent", "EloBracket");

    private static readonly AdditiveUpsert<KeyValuePair<ChampionPairBaselineKey, PairCounter>> BaselinesUpsert =
        ChampionPairFold.BaselinesUpsert("champion_opponent_baseline_stats", "EloBracket");

    // IX_matches_opponent_pending keeps the selection an index scan.
    private static readonly ChampionPairFold Fold = new(
        m => m.OpponentAggregated,
        (self, partner) => partner.TeamId != self.TeamId,
        OpponentBaselineSide.Self,
        OpponentBaselineSide.Enemy,
        PairsUpsert,
        BaselinesUpsert);

    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        var result = await Fold.RunAsync(
            dbContextFactory,
            (int)analysisOptions.Value.QueueId,
            options.Value.MatchBatchSize,
            options.Value.MaxMatchesPerRun,
            timeProvider.GetUtcNow().UtcDateTime,
            ct);

        return new OpponentAggregationSummary(result.Matches, result.Batches, result.PairRows, result.BaselineRows);
    }
}
