namespace Ingestor.Options;

/// <summary>
/// Batch sizing for <c>ChampionPairAggregationProcess</c>, the pass behind the synergy and
/// opposing-pair tables. Same batch size as the matchup fold even though a tracked seat emits
/// nine pair rows (four allies, five enemies) where the matchup fold emits one: the working set
/// is still the batch's participant rows (no timeline JSON), and the upserts are grouped by key
/// before they leave the process, so their array parameters stay bounded by the distinct keys a
/// batch touched, not by the fold count.
/// </summary>
public class PairAggregationOptions : MatchFoldOptions, IIngestorOptions
{
    public const string SectionName = "PairAggregation";

    static string IIngestorOptions.Section => SectionName;
}
