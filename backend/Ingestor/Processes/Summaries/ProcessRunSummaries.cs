using System.Text.Json.Serialization;
using Data.Pipeline;
using Ingestor.Processes.Components.ItemContextAggregation;
using Observability.Ops;

namespace Ingestor.Processes.Summaries;

// Persisted shapes: do not rename a property without a migration plan.
//
// These records are stored in process_runs.summary and rendered as-is by the admin portal,
// so the emitted property names are a contract. Keys another reader depends on (the Riot
// budget ledgers, the Api's ops series) are pinned with [JsonPropertyName] to the constants in
// Data.Pipeline.RunSummaryFields. ProcessRunSummaryJson pins JsonNamingPolicy.CamelCase, and
// new properties are appended last so stored JSON keeps its key order.

/// <summary>Nothing to do: no input selected for this run.</summary>
public sealed record NoWorkSummary(string Reason, int Selected) : IProcessRunSummary;

/// <summary>
/// The run deliberately declined its work (a cadence guard, a spent daily budget), so it is
/// recorded <see cref="ProcessRunStatus.Skipped"/> and a cadence guard never measures from it.
/// </summary>
public sealed record SkippedSummary(string Reason) : IProcessRunSummary
{
    /// <summary>Always true; kept so the stored JSON keeps its <c>skipped</c> key.</summary>
    public bool Skipped { get; } = true;

    ProcessRunStatus IProcessRunSummary.Status => ProcessRunStatus.Skipped;
}

/// <summary>Harvest had nothing to do.</summary>
public sealed record HarvestNoWorkSummary(
    string Reason,
    [property: JsonPropertyName(RunSummaryFields.Harvest.CandidatesInserted)] int CandidatesInserted) : IProcessRunSummary;

/// <summary>Manual seed had nothing to claim.</summary>
public sealed record ManualSeedNoWorkSummary(string Reason, int Claimed) : IProcessRunSummary;

/// <summary>Champion pattern aggregation had no champion to aggregate.</summary>
public sealed record ChampionPatternNoWorkSummary(string Reason, int Patterns) : IProcessRunSummary;

/// <summary>Per-platform scoring outcome.</summary>
public sealed record ScoringPlatformSummary(
    string Platform,
    [property: JsonPropertyName(RunSummaryFields.Scoring.Scored)] int Scored,
    [property: JsonPropertyName(RunSummaryFields.Scoring.Queued)] int Queued);

/// <summary>
/// Scoring outcome, one entry per platform that had scored candidates.
/// <see cref="PromotionCapPerPlatform"/> is the cap applied this run: the claim's per-cycle
/// capacity for new candidates times <c>Intake:PromotionHeadroomFactor</c>, split across
/// platforms and clamped by <c>Scoring:TopNPerPlatform</c>.
/// </summary>
public sealed record ScoringSummary(
    [property: JsonPropertyName(RunSummaryFields.Scoring.Platforms)] IReadOnlyList<ScoringPlatformSummary> Platforms,
    int PromotionCapPerPlatform) : IProcessRunSummary;

/// <summary>
/// Per-platform discovery outcome. <see cref="Error"/> is null for platforms that completed and
/// carries the failure message otherwise.
/// <see cref="ProfileCallsSkipped"/> / <see cref="MasteryCallsSkipped"/> are the calls not made
/// because the stored row was already fresh.
/// </summary>
public sealed record DiscoveryPlatformSummary(
    string Platform,
    int AccountsProcessed,
    int NewAccounts,
    [property: JsonPropertyName(RunSummaryFields.Discovery.CandidatesInserted)] int CandidatesInserted,
    int CandidatesUpdated,
    int RankSnapshotsInserted,
    int RankSnapshotsUpdated,
    int RankSnapshotsUnchanged,
    string? Error,
    int ProfileCallsSkipped,
    int MasteryCallsSkipped);

/// <summary>Discovery outcome, one entry per attempted platform.</summary>
public sealed record DiscoverySummary(
    [property: JsonPropertyName(RunSummaryFields.Discovery.Platforms)] IReadOnlyList<DiscoveryPlatformSummary> Platforms) : IProcessRunSummary;

/// <summary>
/// Per-platform match ingestion outcome. <see cref="MatchesSkipped"/> counts ids already stored,
/// which cost no call; <see cref="MatchesSkippedWrongQueue"/> counts matches fetched and then
/// discarded for being off-queue, calls that stored nothing.
/// </summary>
public sealed record MatchIngestionPlatformSummary(
    string Platform,
    int AccountsProcessed,
    int MatchesInserted,
    int MatchesSkipped,
    int TimelinesUpdated,
    int MatchesSkippedWrongQueue);

/// <summary>
/// Match ingestion outcome, with a per-platform breakdown.
/// <see cref="AccountsValidated"/> counts accounts whose candidates moved Processing → Validated;
/// it is the only record of a validation once retention prunes the candidate row.
/// <see cref="ExpiredCandidatesReleased"/> / <see cref="ExpiredClaimsReleased"/> are rows a
/// previous run died holding, reaped before claiming; a healthy steady state reports zeroes.
/// <see cref="AccountsWithoutNewMatches"/> counts visits that spent a match-ids call to learn the
/// player had not played, which judges the claim's ordering.
/// <see cref="MainsReactivated"/> counts inactive mains the fresh matches showed played again.
/// </summary>
public sealed record MatchIngestionSummary(
    int AccountsProcessed,
    [property: JsonPropertyName(RunSummaryFields.MatchIngestion.MatchesInserted)] int MatchesInserted,
    [property: JsonPropertyName(RunSummaryFields.MatchIngestion.MatchesSkipped)] int MatchesSkipped,
    [property: JsonPropertyName(RunSummaryFields.MatchIngestion.TimelinesUpdated)] int TimelinesUpdated,
    int Errors,
    [property: JsonPropertyName(RunSummaryFields.MatchIngestion.AccountsValidated)] int AccountsValidated,
    int ExpiredCandidatesReleased,
    int ExpiredClaimsReleased,
    int MatchesSkippedWrongQueue,
    IReadOnlyList<MatchIngestionPlatformSummary> ByPlatform,
    int AccountsWithoutNewMatches = 0,
    int MainsReactivated = 0) : IProcessRunSummary;

/// <summary>
/// Manual seed outcome for the claimed batch. <c>NoSummonerOnPlatform</c> counts Riot IDs that
/// resolve on the regional cluster but have no summoner on the submitted platform.
/// </summary>
public sealed record ManualSeedSummary(
    int Claimed,
    int Ingested,
    int NotFound,
    int Failed,
    [property: JsonPropertyName(RunSummaryFields.ManualSeed.CandidatesQueued)] int CandidatesQueued,
    int NoSummonerOnPlatform = 0) : IProcessRunSummary;

/// <summary>
/// Participant harvest outcome, including the anti-starvation coverage split between
/// newly-discovered and already-known (puuid, champion) pairs.
/// </summary>
public sealed record HarvestSummary(
    [property: JsonPropertyName(RunSummaryFields.Harvest.CandidatesInserted)] int CandidatesInserted,
    int CandidatesUpdated,
    int AccountsCreated,
    int EligibleNew,
    int SelectedNew,
    int EligibleKnown,
    int SelectedKnown,
    bool BudgetExhausted) : IProcessRunSummary;

/// <summary>How many ladder entries one tier contributed to a sync run.</summary>
public sealed record LadderSyncTierSummary(string Tier, int EntriesFetched);

/// <summary>
/// Ladder sync outcome. <see cref="ApexCalls"/> counts the whole-tier reads, which run every
/// cycle, and <see cref="PagedCalls"/> the budgeted per-division pages. The ratio of
/// <see cref="AccountsMatched"/> to <see cref="EntriesFetched"/>, per <see cref="Tiers"/>, says
/// whether a swept tier earns its page cost.
/// </summary>
public sealed record LadderSyncSummary(
    [property: JsonPropertyName(RunSummaryFields.LadderSync.ApexCalls)] int ApexCalls,
    [property: JsonPropertyName(RunSummaryFields.LadderSync.PagedCalls)] int PagedCalls,
    int FailedCalls,
    int EntriesFetched,
    int AccountsMatched,
    int RankInserted,
    int RankUpdated,
    int RankUnchanged,
    IReadOnlyList<LadderSyncTierSummary> Tiers) : IProcessRunSummary;

/// <summary>
/// Account refresh outcome, split by profile and rank sub-step. <see cref="ProfileSkippedFresh"/>
/// counts account-v1 calls not made because the stored profile is younger than
/// <c>AccountRefresh:ProfileSyncFreshness</c>.
/// </summary>
public sealed record AccountRefreshSummary(
    int Selected,
    int ProfileUpdated,
    int ProfileRecovered,
    int ProfileInvalidated,
    int ProfileSkipped,
    int ProfileFailed,
    int RankInserted,
    int RankUpdated,
    int RankUnchanged,
    int RankSkippedUnranked,
    int RankSkippedFresh,
    int RankFailed,
    int ProfileSkippedFresh) : IProcessRunSummary;

/// <summary>
/// Main analysis outcome. <see cref="SampleRetired"/> / <see cref="SampleRestored"/> are the stat
/// rows flagged because their matches are gone and un-flagged because games came back.
/// </summary>
public sealed record MainAnalysisSummary(
    int AccountsProcessed,
    int StatsUpserted,
    int StatsRemoved,
    [property: JsonPropertyName(RunSummaryFields.MainAnalysis.DemotedAccounts)] int DemotedAccounts,
    int SampleRetired = 0,
    int SampleRestored = 0) : IProcessRunSummary;

/// <summary>Champion-mastery activity check outcome.</summary>
public sealed record MainActivitySummary(
    int AccountsChecked,
    int MainsDeactivated,
    int MainsReactivated,
    int AccountsFailed,
    int AccountsSkipped) : IProcessRunSummary;

/// <summary>
/// Pattern aggregation outcome. The counts are those of the slices this run rebuilt, not of the
/// whole retained window: <see cref="Matches"/> pending matches touched <see cref="Slices"/>
/// (account, champion, patch, platform) slices.
/// </summary>
public sealed record ChampionPatternAggregationSummary(
    int SourceRows,
    int Scopes,
    int Patterns,
    int GameVersions,
    int Champions,
    int Matches,
    int Slices) : IProcessRunSummary;

/// <summary>Elo-bracket enrichment outcome.</summary>
public sealed record EloBracketEnrichmentSummary(int Stamped, int Deferred, int Batches) : IProcessRunSummary;



/// <summary>
/// Champion synergy aggregation outcome. The two upsert counts tell a run that folded matches but
/// wrote nothing (every match off-position or untracked) from one that had nothing to fold.
/// </summary>
public sealed record SynergyAggregationSummary(
    int Matches,
    int Batches,
    int PairRows,
    int BaselineRows) : IProcessRunSummary;

/// <summary>Champion opposing-pair aggregation outcome: matches and batches, plus the two upsert counts.</summary>
public sealed record OpponentAggregationSummary(
    int Matches,
    int Batches,
    int PairRows,
    int BaselineRows) : IProcessRunSummary;

/// <summary>
/// Champion scaling aggregation outcome: matches and batches, the cohort members folded, and the
/// (champion, lane, patch, band, bucket) rows they touched.
/// </summary>
public sealed record ScalingAggregationSummary(
    int Matches,
    int Batches,
    int Participants,
    int Rows) : IProcessRunSummary;

/// <summary>
/// Champion ban aggregation outcome. <see cref="ScopeRows"/> counts the (patch, elo band)
/// denominators touched and <see cref="BanRows"/> the champion counts, so a run whose matches all
/// folded into the ALL band alone (every participant still awaiting elo enrichment) shows a scope
/// count of one.
/// </summary>
public sealed record BanAggregationSummary(
    int Matches,
    int Batches,
    int BanRows,
    int ScopeRows) : IProcessRunSummary;

/// <summary>
/// Outcome of one <c>ChampionProfileAggregationProcess</c> run: matches flagged, participants that
/// carried the context fields and were folded, and distinct (champion, position, patch) rows touched.
/// </summary>
public sealed record ChampionProfileAggregationSummary(
    int Matches,
    int Batches,
    int Participants,
    int Rows) : IProcessRunSummary;

/// <summary>
/// Outcome of one <c>ChampionItemContextAggregationProcess</c> run: matches flagged, participants
/// folded, slices touched and verdicts rebuilt, plus where the run's decisions sat on each in-game
/// axis of what the enemies had built, the measurement those axes' bands are calibrated from.
/// </summary>
public sealed record ChampionItemContextAggregationSummary(
    int Matches,
    int Batches,
    int Participants,
    int Scopes,
    int Verdicts,
    IReadOnlyDictionary<string, BuiltAxisQuantiles>? BuiltAxes = null) : IProcessRunSummary;

/// <summary>
/// Daily storage snapshot outcome. <see cref="Written"/> and the Mongo counters (read through
/// <c>dbStats</c> / <c>$collStats</c>) are 0 when Mongo is unconfigured: a completed run that
/// persisted nothing, not a failure.
/// </summary>
public sealed record StorageSnapshotSummary(
    int Tables,
    int Written,
    long DatabaseBytes,
    int MongoCollections,
    int MongoWritten,
    long MongoBytes) : IProcessRunSummary;

/// <summary>
/// Candidate-stock snapshot outcome. <see cref="Written"/> is 0 when Mongo is unconfigured, a
/// completed run that persisted nothing. <see cref="Candidates"/> is the whole
/// <c>main_candidates</c> population at snapshot time, the sum of every series.
/// </summary>
public sealed record CandidateStockSnapshotSummary(
    int Platforms,
    int Series,
    int Written,
    long Candidates) : IProcessRunSummary;

/// <summary>
/// Champion game count refresh outcome. <see cref="Slices"/> is the <c>(queue, patch, platform)</c>
/// slices the recomputed rollup holds, <see cref="SlicesRemoved"/> the ones no stored match belongs
/// to any more, <see cref="Rows"/> the rows written and <see cref="Games"/> their sum.
/// </summary>
public sealed record ChampionGameCountRefreshSummary(
    int Slices,
    int SlicesRemoved,
    int Rows,
    long Games) : IProcessRunSummary;


/// <summary>
/// Matchup aggregation outcome: game counters and lane verdicts. <see cref="JudgedLanes"/> counts
/// lanes where both participants had a 15-minute snapshot, so comparing it with
/// <see cref="Matches"/> shows how much of the pool has no timeline. <see cref="GoldLeadThreshold"/>
/// is recorded because it defines what the stored counters mean.
/// </summary>
public sealed record MatchupAggregationSummary(
    int Matches,
    int Batches,
    int JudgedLanes,
    int Rows,
    int GoldLeadThreshold) : IProcessRunSummary;

/// <summary>The patches retention kept for one platform.</summary>
public sealed record RetainedPatchesSummary(string PlatformId, IReadOnlyList<string> Patches);

/// <summary>Match data retention outcome across every deletion and pruning arm.</summary>
public sealed record MatchDataRetentionSummary(
    int RetainedPatchCount,
    int QueueId,
    int DeletedMatches,
    int DeletedParticipants,
    int DeletedNonRankedMatches,
    int PrunedCandidates,
    // Queued candidates pushed back to Scored by the queue-depth cap. Nothing is deleted: the rows
    // leave a queue the claim could not reach and re-enter the promotion ranking.
    int DemotedQueuedCandidates,
    int PrunedSnapshotMatches,
    int DeletedIntermediateSnapshots,
    int DeletedAggregateScopes,
    int DeletedMatchupStats,
    // Same-team pair rows and their baselines, deleted together in one transaction.
    int DeletedSynergyStats,
    // The build half of the two-level retention: patches whose patterns and panel tables this run
    // purged (their scopes and light record stay), and the patterns removed.
    IReadOnlyList<string> BuildPurgedPatches,
    int DeletedBuildPatterns,
    IReadOnlyList<RetainedPatchesSummary> RetainedPatchesByPlatform,
    // Whether this run deleted enough participants to vacuum the raw match tables.
    bool VacuumedAfterPurge,
    // The other panel families of the full purge, each counted on its own.
    int DeletedOpponentStats = 0,
    int DeletedScalingStats = 0,
    int DeletedContextStats = 0,
    int DeletedBenchmarkStats = 0) : IProcessRunSummary;
