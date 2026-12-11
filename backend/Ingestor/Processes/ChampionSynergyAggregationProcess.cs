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
/// Incrementally pre-aggregates same-team champion co-occurrence into
/// <c>champion_synergy_stats</c>, plus the marginal win rates the synergy metric is
/// measured against into <c>champion_synergy_baseline_stats</c> (#922).
///
/// This is <see cref="ChampionMatchupLeadAggregationProcess"/>'s design, reused
/// wholesale: each match is folded exactly once (gated by
/// <see cref="Match.SynergyAggregated"/>) into additive rows via
/// <c>ON CONFLICT DO UPDATE SET x = x + EXCLUDED.x</c>, so a cycle costs what was
/// ingested since the last run rather than what is retained in total — the
/// regression #811 had to undo for matchups. Rows carry no sample floor; the read
/// side folds them to the requested patch / elo scope and floors the merged total.
/// Aged-out patches are never revisited, so their rows freeze once retention drops
/// their matches, exactly as matchup rows do.
///
/// Two things differ from the matchup fold:
///
/// 1. <b>Four pairs per participant, not one opponent.</b> The matchup fold pairs a
///    tracked participant with the enemy in the same lane; this one pairs it with
///    each teammate in another canonical lane. Same asymmetry, though: the
///    (champion, position) side is always a tracked account and the partner side is
///    whoever was on the team, because the question being answered is "you play X —
///    who should your friends play?". The tracked side is the shared
///    <see cref="ChampionCohort"/> — a main of the champion they are playing, in a
///    game that is not a remake — since #1365; it used to be the wider "any account we
///    know", which is the cohort mismatch #1087 had already fixed for matchups while
///    this fold kept counting a different population from the
///    header above them. The <b>partner</b> side stays everyone: the expected value the
///    metric subtracts is built from an ally drawn near the population mean, so
///    narrowing it would bias every synergy on the site (#922).
///
/// 2. <b>It also writes baselines.</b> Synergy is observed minus expected win rate,
///    and expected needs each champion's marginal rate. Deriving those from another
///    aggregate would compare cohorts that do not match (different queue gates,
///    different retention state), so the same fold emits them: a <c>SELF</c> row for
///    the tracked participant and an <c>ALLY</c> row for each teammate. Both sides
///    are needed separately — see <see cref="ChampionSynergyBaselineStat"/>.
///
/// There is no <see cref="Match.TimelineIngested"/> gate. The matchup process keeps
/// one for cohort continuity with the aggregate it inherited from #606; this
/// aggregate is new, needs only participant rows, and gating it would silently
/// exclude every timeline-less match from the synergy pool for no benefit.
/// </summary>
[PipelineStep(JobMode.SynergyAggregationOnly)]
public sealed class ChampionSynergyAggregationProcess(
    IOptions<MainAnalysisOptions> analysisOptions,
    IOptions<SynergyAggregationOptions> options,
    IDbContextFactory<TrueMainDbContext> dbContextFactory,
    TimeProvider timeProvider) : IIngestorProcess
{
    private static readonly AdditiveUpsert<KeyValuePair<ChampionPairKey, PairCounter>> PairsUpsert =
        ChampionPairFold.PairsUpsert("champion_synergy_stats", "Partner", "elo_bracket");

    private static readonly AdditiveUpsert<KeyValuePair<ChampionPairBaselineKey, PairCounter>> BaselinesUpsert =
        ChampionPairFold.BaselinesUpsert("champion_synergy_baseline_stats", "elo_bracket");

    // IX_matches_synergy_pending keeps the selection an index scan.
    private static readonly ChampionPairFold Fold = new(
        m => m.SynergyAggregated,
        // Same team, different lane. Comparing positions rather than identities is what
        // excludes the tracked seat from its own partner list, and it also makes
        // duplicate-position dirty data (the admin data-quality "duplicateChampion" case)
        // degrade to three partners instead of pairing a player with themselves.
        (self, partner) => partner.TeamId == self.TeamId && partner.TeamPosition != self.TeamPosition,
        SynergyBaselineSide.Self,
        SynergyBaselineSide.Ally,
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

        return new SynergyAggregationSummary(result.Matches, result.Batches, result.PairRows, result.BaselineRows);
    }
}
