using System.ComponentModel.DataAnnotations;
using Observability.Configuration;

namespace Ingestor.Options;

public class MatchDataRetentionOptions : IIngestorOptions
{
    public const string SectionName = "MatchDataRetention";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>Its entry on the admin configuration page.</summary>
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
    /// Patches whose deleted matches keep every seat truncated in <c>truncated_match_seats</c>, which
    /// widens matchup and draft samples past the full-match window. 0 keeps nothing: matches are deleted whole.
    /// </summary>
    public int TruncatedRetainedPatchCount { get; set; } = 4;

    /// <summary>
    /// Patches whose tracked accounts' truncated seats stay for their profiles, counted from the newest and
    /// never narrower than <see cref="TruncatedRetainedPatchCount"/>.
    /// </summary>
    public int TruncatedTrackedRetainedPatchCount { get; set; } = 8;

    /// <summary>
    /// Non-ranked matches deleted per transaction when draining queues other than the tracked one
    /// (<see cref="Core.Options.MainAnalysisOptions.QueueId"/>). Small so the cascading delete never grows
    /// one transaction's lock footprint or WAL into a spike on a tight disk; the drain makes committed
    /// progress across batches and runs.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int NonRankedDeleteBatchSize { get; set; } = 500;

    /// <summary>
    /// Expired-patch matches deleted per transaction when a patch drops out of the retained window. A whole
    /// patch in one transaction would blow the command timeout on the cascading delete, and the rollback
    /// would mean retention never progresses.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int ExpiredPatchDeleteBatchSize { get; set; } = 500;

    /// <summary>
    /// Participants deleted by one run past which it ends with a <c>VACUUM (ANALYZE)</c> of the raw match
    /// tables, so the game count refresh after it does not read a table whose visibility map the purge just
    /// cleared. Set between what an ordinary run deletes and a whole platform's patch dropping out of the
    /// window. <c>0</c> leaves the work to autovacuum.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int VacuumAfterDeletedParticipants { get; set; } = 100_000;

    /// <summary>
    /// Number of most-recent patches whose champion aggregates (scopes+patterns, matchup, synergy and ban
    /// stats) are retained. <c>0</c> (default) disables aggregate retention: old-patch aggregates are the
    /// site's patch history and can never be recomputed once their raw matches are gone. Set a positive
    /// value only where history has no value (e.g. preprod).
    /// </summary>
    [Range(0, int.MaxValue)]
    public int AggregateRetainedPatchCount { get; set; }

    /// <summary>
    /// Number of live patches whose build-level champion aggregates are kept. A patch outside the platform
    /// windows (<c>RetainedPatchWindow</c>, the pattern aggregation's "live" rule) loses its patterns and
    /// every per-patch panel table but keeps its account-level scopes (which the truemains leaderboard and
    /// the persona "last game" sum over every patch) and its light record (<c>champion_patch_stats</c>, read
    /// by the trend). A patch whose light record is missing is never purged. <c>0</c> (default) disables it.
    /// </summary>
    [Range(0, int.MaxValue)]
    public int BuildAggregateRetainedPatchCount { get; set; }

    /// <summary>
    /// Whether retention prunes a timeline-ingested match's snapshots down to the canonical marks
    /// (5/10/15/20/30). The marks survive, so every snapshot reader is unaffected.
    /// </summary>
    public bool PruneTimelineSnapshots { get; set; } = true;

    /// <summary>
    /// Matches whose intermediate-minute snapshots are pruned per transaction. Small so the prune makes
    /// committed progress without growing one transaction's lock footprint or WAL.
    /// </summary>
    public int TimelineSnapshotPruneBatchSize { get; set; } = 500;
}
