using System.ComponentModel.DataAnnotations;

namespace Ingestor.Options;

/// <summary>
/// Sizing and the rebuild switch for <c>ChampionPatternAggregationProcess</c>.
/// </summary>
public class PatternAggregationOptions : IIngestorOptions
{
    public const string SectionName = "PatternAggregation";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>
    /// Accounts whose slices are rebuilt per transaction. The working set is every retained game those
    /// accounts played on the champions being rebuilt, item and skill timelines included, so this bounds the
    /// heap.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int AccountsPerBatch { get; set; } = 500;

    /// <summary>
    /// Pending matches handled per step: their slices are rebuilt, then they are flagged. It is what a run that
    /// is cut short keeps, so a full rebuild that outlives a deploy still makes progress a step at a time.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MatchesPerStep { get; set; } = 2000;

    /// <summary>
    /// Sends every match of the retained window back to the aggregation at the start of the run, so every live
    /// slice is rebuilt. For the day the slice shape or a dimension changes or
    /// <c>MainAnalysis:AggregateNonMainPopulation</c> is flipped; set it for one run and take it off again:
    /// left on, every run costs the full rebuild the incremental fold exists to avoid.
    /// </summary>
    public bool RebuildAll { get; set; }
}
