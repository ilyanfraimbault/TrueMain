using System.ComponentModel.DataAnnotations;
using Data.Configuration;

namespace Ingestor.Options;

public class MatchDataRetentionOptions : IIngestorOptions
{
    public const string SectionName = "MatchDataRetention";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page (#1034).</summary>
    public static EffectiveConfigurationSectionDescriptor ConfigurationPage { get; } = new()
    {
        SectionName = SectionName,
        OptionsType = typeof(MatchDataRetentionOptions),
        Title = "Match data retention",
        Description =
            "How many patches of raw match data (and, separately, of frozen champion "
            + "aggregates) are kept before retention deletes them, and the batch sizes that "
            + "keep each deletion pass from blowing a single transaction's lock footprint."
    };

    [Range(1, int.MaxValue)]
    public int RetainedPatchCount { get; set; } = 2;

    /// <summary>
    /// Patches whose deleted matches keep every seat truncated in <c>truncated_match_seats</c>
    /// (#2368): what widens matchup and draft samples past the full-match window. 0 keeps
    /// nothing: retention then deletes matches whole, as it did before.
    /// </summary>
    public int TruncatedRetainedPatchCount { get; set; } = 4;

    /// <summary>
    /// Patches whose tracked accounts' truncated seats stay for their profiles (#2358), counted
    /// from the newest and never narrower than <see cref="TruncatedRetainedPatchCount"/>.
    /// </summary>
    public int TruncatedTrackedRetainedPatchCount { get; set; } = 8;

    /// <summary>
    /// Number of non-ranked matches deleted per transaction when draining queues
    /// other than the tracked one (<see cref="Core.Options.MainAnalysisOptions.QueueId"/>).
    /// Kept small so the cascading delete of timeline snapshots / kill positions
    /// never grows a single transaction's lock footprint or WAL into a spike that
    /// could re-fill a tight disk — the drain makes incremental, committed progress
    /// across batches (and across runs if interrupted).
    /// </summary>
    [Range(1, int.MaxValue)]
    public int NonRankedDeleteBatchSize { get; set; } = 500;

    /// <summary>
    /// Number of expired-patch matches deleted per transaction when a patch drops
    /// out of the retained window. A whole patch expiring is hundreds of thousands
    /// of matches; deleting them in one transaction let the cascading removal of
    /// timeline snapshots / kill positions blow the command timeout on every run,
    /// and the rollback meant retention never made progress (#988).
    /// </summary>
    [Range(1, int.MaxValue)]
    public int ExpiredPatchDeleteBatchSize { get; set; } = 500;

    /// <summary>
    /// Participants deleted by one run from which it ends with a <c>VACUUM (ANALYZE)</c> of
    /// the raw match tables (#2444), so that the game count refresh following it does not
    /// read a table whose visibility map the purge just cleared. Set between what an
    /// ordinary run deletes (a few thousand at most) and a whole platform's patch dropping
    /// out of the window. <c>0</c> disables it and leaves the work to autovacuum.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int VacuumAfterDeletedParticipants { get; set; } = 100_000;

    /// <summary>
    /// Number of most-recent patches whose champion aggregates (scopes+patterns,
    /// matchup stats, synergy stats, ban stats) are retained. <c>0</c>
    /// (the default) disables aggregate retention entirely: old-patch aggregates
    /// stay frozen forever, which is the production behaviour (#466) — they are
    /// the site's patch history and can never be recomputed once their raw
    /// matches are retired. Set to a positive value only on environments that
    /// must stay small (e.g. preprod), where history has no value.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int AggregateRetainedPatchCount { get; set; }

    /// <summary>
    /// Number of live patches whose <em>build-level</em> champion aggregates are kept
    /// (#1958, production's half of the two-level retention of #1467). A patch outside
    /// the platform windows (<c>RetainedPatchWindow</c>, the same "live" rule the
    /// pattern aggregation uses) loses its patterns and every per-patch panel table —
    /// matchups, synergies, scaling, profiles, item context, benchmarks — but keeps its
    /// account-level scopes, which the truemains leaderboard and the persona "last game"
    /// sum over every patch, and its light record (<c>champion_patch_stats</c>), which the
    /// trend reads. A patch whose light record is missing is never purged. <c>0</c> (the
    /// default) disables it.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int BuildAggregateRetainedPatchCount { get; set; }

    /// <summary>
    /// Whether retention prunes a timeline-ingested match's snapshots down to the
    /// canonical marks (5/10/15/20/30) (#694). Enabled by default: matches ingested
    /// while the dense per-minute grid was still written carry intermediate minutes
    /// nothing reads (the grid grew to tens of GB). The canonical marks survive, so
    /// every snapshot reader is unaffected.
    /// </summary>
    public bool PruneTimelineSnapshots { get; set; } = true;

    /// <summary>
    /// Number of matches whose intermediate-minute snapshots are pruned
    /// per transaction. Kept small so the one-off backfill delete (tens of millions
    /// of rows across the existing dense grid) makes incremental, committed progress
    /// without growing a single transaction's lock footprint or WAL.
    /// </summary>
    public int TimelineSnapshotPruneBatchSize { get; set; } = 500;
}
