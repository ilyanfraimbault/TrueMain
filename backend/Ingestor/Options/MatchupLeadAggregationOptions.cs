namespace Ingestor.Options;

/// <summary>
/// Batch sizing for <c>ChampionMatchupLeadAggregationProcess</c>: a batch loads its matches with
/// their participants and canonical-interval timeline snapshots.
/// </summary>
public class MatchupLeadAggregationOptions : MatchFoldOptions, IIngestorOptions
{
    public const string SectionName = "MatchupLeadAggregation";

    static string IIngestorOptions.Section => SectionName;
}
