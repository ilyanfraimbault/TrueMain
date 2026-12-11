using System.ComponentModel.DataAnnotations;

namespace Ingestor.Options;

/// <summary>
/// Batch sizing and thresholds for <c>ChampionProfileAggregationProcess</c> (#1449), the
/// incremental fold behind <c>champion_profile_stats</c>. A batch loads ten slim participant
/// rows and up to twenty 10/15-minute snapshots per match, never the ItemEvents jsonb.
/// </summary>
public class ChampionProfileAggregationOptions : MatchFoldOptions, IIngestorOptions
{
    public const string SectionName = "ChampionProfileAggregation";

    static string IIngestorOptions.Section => SectionName;

    /// <summary>
    /// Base attack range at or above which a champion is stored as ranged. Melee
    /// champions sit at 125–200 (Rakan's 300 is the melee outlier), ranged ones at 425
    /// and up (Gnar's 400 is the ranged outlier), so the gap between 300 and 400 is where
    /// the line goes.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int RangedAttackRangeThreshold { get; set; } = 350;
}
