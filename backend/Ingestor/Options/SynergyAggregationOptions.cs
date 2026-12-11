namespace Ingestor.Options;

/// <summary>
/// Batch sizing for <c>ChampionSynergyAggregationProcess</c> (#922), the incremental
/// fold behind <c>champion_synergy_stats</c>. Same batch size as the matchup/lead fold even
/// though a synergy fold emits ~4 pair rows per tracked participant instead of one: the
/// working set is still just the participant rows of the batch (no timeline JSON), and the
/// upserts are grouped by key before they leave the process, so a batch's array parameters
/// stay bounded by the number of distinct keys it touched, not by the fold count.
/// </summary>
public class SynergyAggregationOptions : MatchFoldOptions, IIngestorOptions
{
    public const string SectionName = "SynergyAggregation";

    static string IIngestorOptions.Section => SectionName;
}
