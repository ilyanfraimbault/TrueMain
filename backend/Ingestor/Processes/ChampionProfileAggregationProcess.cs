using Core.Options;
using Data;
using Data.Aggregation;
using Data.BuildFacts;
using Data.Entities;
using Data.Pipeline;
using Data.Statics;
using Ingestor.Options;
using Ingestor.Processes.Components.IncrementalFolds;
using Ingestor.Processes.Components.ProfileAggregation;
using Ingestor.Processes.Summaries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ingestor.Processes;

/// <summary>
/// Incrementally folds each match into <c>champion_profile_stats</c> (#1449) — and, in the
/// same pass and transaction, the per-build-archetype damage sums of
/// <c>champion_damage_profile_stats</c> (#1905): per
/// <c>(champion, position, patch)</c>, the additive sums of what the champion did —
/// damage split by type, healing and shielding, crowd control, damage taken and
/// mitigated, gold and XP leads over the lane opponent at 10 and 15 minutes, and the
/// item archetypes it completed — plus its ranged flag from Data Dragon.
///
/// Structurally <see cref="ChampionBanAggregationProcess"/> again: one fold per match
/// gated by <see cref="Match.ProfileAggregated"/>, additive rows via
/// <c>ON CONFLICT DO UPDATE SET x = x + EXCLUDED.x</c>, aged-out patches never revisited
/// (#466). Four things are specific to profiles:
///
/// 1. <b>The full pool, not the champion cohort.</b> A profile describes the champion,
///    not its mains, so every participant counts — harvested rows included. The
///    whole-match rules of <see cref="ChampionCohort"/> still apply: a remake is not a
///    game, and a participant without a canonical position has no lane.
///
/// 2. <b>Only participants carrying the #1448 context fields contribute.</b> The
///    matches ingested before those columns existed read <c>NULL</c> there; they are
///    flagged like any other match but add nothing, so the first pass over the retained
///    history is a scan, not a dilution. The lane and item families keep their own
///    denominators because their sources can be missing for a game the context fields
///    were measured on (a game that ended before 15 minutes, a patch whose item branch
///    is not published).
///
/// 3. <b>Item metadata is fatal, champion statics are not.</b> A metadata outage aborts
///    the run — flagging a match without its
///    archetypes would lose them for good. The ranged flag is a static attribute stored
///    with <c>COALESCE</c>, so a Data Dragon outage just leaves it for the next batch.
///
/// 4. <b>Nothing is divided here.</b> Shares, means and per-minute rates are read-time
///    arithmetic over the sums, which keeps the fold additive and lets the read side
///    change a normalisation without re-folding anything.
/// </summary>
[PipelineStep(JobMode.ChampionProfileAggregationOnly)]
public sealed class ChampionProfileAggregationProcess(
    IOptions<MainAnalysisOptions> analysisOptions,
    IOptions<ChampionProfileAggregationOptions> options,
    IItemMetadataProvider itemMetadataProvider,
    IChampionStaticsProvider championStaticsProvider,
    IDbContextFactory<TrueMainDbContext> dbContextFactory,
    TimeProvider timeProvider) : IIngestorProcess
{
    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        var rangedThreshold = options.Value.RangedAttackRangeThreshold;
        var aggregatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;

        var participants = 0;
        var rows = 0;

        // The item metadata is cached per patch by its provider (#2574). What is cached here is
        // derived: the ranged flag per champion, built once per patch per run, and the patches
        // whose statics were unavailable — so an outage costs one warning per patch per run
        // rather than one per match, since the provider does not remember a failed load.
        var rangedByPatch = new Dictionary<string, IReadOnlyDictionary<int, bool>?>(StringComparer.Ordinal);

        // TimelineIngested for the same reason the matchup fold gates on it: the lane
        // leads read the 10/15-minute snapshots, and flagging a match whose timeline
        // has not arrived would lose its lanes for good. IX_matches_profile_pending
        // keeps this an index scan once the initial backlog is drained.
        var (processedMatches, batches) = await IncrementalMatchFold.RunAsync(
            dbContextFactory,
            (int)analysisOptions.Value.QueueId,
            m => !m.ProfileAggregated && m.TimelineIngested,
            options.Value.MatchBatchSize,
            options.Value.MaxMatchesPerRun,
            async (db, matchIds, token) =>
            {
                var batch = await ChampionProfileBatch.LoadAsync(db, matchIds, token);
                var fold = await FoldAsync(batch, rangedByPatch, rangedThreshold, token);
                await IncrementalMatchFold.CommitBatchAsync(
                    db,
                    matchIds,
                    m => m.ProfileAggregated,
                    async write =>
                    {
                        await ChampionProfileUpsert.WriteAsync(db, fold.Profiles, aggregatedAtUtc, write);
                        await ChampionDamageProfileUpsert.WriteAsync(db, fold.DamageProfiles, aggregatedAtUtc, write);
                    },
                    token);

                participants += fold.Participants;
                rows += fold.Profiles.Count;
            },
            ct);

        return new ChampionProfileAggregationSummary(processedMatches, batches, participants, rows);
    }

    private async Task<ChampionProfileFold> FoldAsync(
        ChampionProfileBatch batch,
        Dictionary<string, IReadOnlyDictionary<int, bool>?> rangedByPatch,
        int rangedThreshold,
        CancellationToken ct)
    {
        var fold = new ChampionProfileFold();
        foreach (var (matchId, match, patch, seats) in batch.FoldableMatches())
        {
            var itemMetadata = (await itemMetadataProvider.GetItemsAsync(match.GameVersion, ct)).Require("Item metadata");
            var ranged = await GetRangedAsync(rangedByPatch, patch, match.GameVersion, rangedThreshold, ct);
            fold.AddMatch(matchId, match, patch, seats, batch.Readings, itemMetadata, ranged);
        }

        return fold;
    }

    private async Task<IReadOnlyDictionary<int, bool>?> GetRangedAsync(
        Dictionary<string, IReadOnlyDictionary<int, bool>?> cache,
        string patch,
        string gameVersion,
        int rangedThreshold,
        CancellationToken ct)
    {
        if (cache.TryGetValue(patch, out var ranged))
        {
            return ranged;
        }

        // A static attribute must never abort a fold: the flag is COALESCEd on write, so the
        // next batch or run that can reach Data Dragon fills it in.
        var statics = await championStaticsProvider.GetChampionsAsync(gameVersion, ct);
        ranged = statics.Value?.ToDictionary(kv => kv.Key, kv => kv.Value.AttackRange >= rangedThreshold);

        cache[patch] = ranged;
        return ranged;
    }
}
