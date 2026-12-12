using System.ComponentModel.DataAnnotations;

namespace Ingestor.Options;

/// <summary>
/// The batch sizing every incremental match fold shares: how many pending matches one
/// transaction folds, and how many one run folds at most. Each fold keeps its own section and
/// keys (<c>SynergyAggregation:MatchBatchSize</c>, ...); one whose working set differs sets other
/// defaults in its constructor.
/// </summary>
public abstract class MatchFoldOptions
{
    /// <summary>
    /// Pending matches loaded and folded per transaction. Kept modest so a batch's working set
    /// and its upsert / flag transaction stay bounded; the run loops batches until the per-run
    /// cap or the pending backlog is exhausted.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MatchBatchSize { get; set; } = 500;

    /// <summary>
    /// Upper bound on matches folded in a single run, so a backfill — a fold flag that ships
    /// false on every retained match — is spread across scheduled runs instead of blocking one
    /// pipeline pass for hours. 0 means no cap (drain every pending match in one run).
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MaxMatchesPerRun { get; set; } = 20000;
}
