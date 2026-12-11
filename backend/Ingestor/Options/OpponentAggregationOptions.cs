namespace Ingestor.Options;

/// <summary>
/// Batch sizing for <c>ChampionOpponentAggregationProcess</c> (#1713). Same shape and
/// defaults as <see cref="SynergyAggregationOptions"/>: the fold reads the same
/// participant rows and emits five opposing pairs per tracked seat where the synergy
/// fold emits four.
/// </summary>
public class OpponentAggregationOptions : MatchFoldOptions, IIngestorOptions
{
    public const string SectionName = "OpponentAggregation";

    static string IIngestorOptions.Section => SectionName;
}
