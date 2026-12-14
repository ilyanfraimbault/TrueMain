using System.ComponentModel.DataAnnotations;
using Core.Lol.Map;
using Core.Truemains;

namespace Core.Options;

public class MainAnalysisOptions
{
    /// <summary>
    /// Whether the champion pattern aggregation folds the non-main population alongside the mains
    /// (the truemains toggle).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Off by default on purpose: the process runs every pipeline cycle, so turning it on takes effect
    /// on the next run after a deploy. Widening multiplies the source rows several times over in the
    /// process with the largest working set, whose per-champion chunking has not been measured at that
    /// volume; the flag lets it be measured first.
    /// </para>
    /// <para>
    /// While off, the aggregate holds mains only and the toggle's "everyone" state returns the same rows
    /// as "truemains". Reads filter on the persisted flag either way.
    /// </para>
    /// </remarks>
    public bool AggregateNonMainPopulation { get; set; }

    [Range(1, int.MaxValue)]
    public int BatchSize { get; set; } = 100;

    /// <summary>
    /// Number of accounts to process per database transaction.
    /// Higher values reduce transaction overhead but increase the amount of work lost on rollback.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int ProcessingBatchSize { get; set; } = 100;

    [Range(1, int.MaxValue)]
    public int MatchesToConsider { get; set; } = 50;
    public LolQueueId QueueId { get; set; } = LolQueueId.RankedSoloDuo;
    [Range(0d, 1d)]
    public double PlayRateThreshold { get; set; } = 0.2;

    /// <summary>
    /// Lowest adaptive main threshold, applied to maximally under-covered champions (coverage deficit
    /// 1); the effective threshold interpolates between <see cref="PlayRateThreshold"/> and this. Must
    /// be &lt;= <see cref="PlayRateThreshold"/>; equal disables the relaxation.
    /// </summary>
    /// <remarks>
    /// Also the floor the dedication score rescales commitment from, so the bottom of that scale stays
    /// reachable: the default is <see cref="DedicationScore.CommitmentFloor"/>, and the configured value
    /// is threaded into scoring, so retuning this moves both.
    /// </remarks>
    [Range(0d, 1d, MaximumIsExclusive = true)]
    public double PlayRateFloor { get; set; } = DedicationScore.CommitmentFloor;

    public double OtpPlayRateThreshold { get; set; } = 0.85;
    [Range(0d, 1d)]
    public double CriticalPlayRateThreshold { get; set; } = 0.1;
    [Range(1, int.MaxValue)]
    public int MinMatchesToEvaluate { get; set; } = 20;
    [Range(0, int.MaxValue)]
    public int RecomputeAfterHours { get; set; } = 24;
}
