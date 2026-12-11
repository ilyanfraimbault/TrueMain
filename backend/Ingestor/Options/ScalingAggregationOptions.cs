namespace Ingestor.Options;

/// <summary>
/// Batch sizing for <c>ChampionScalingAggregationProcess</c> (#1368). Lighter per match than
/// its siblings — one row per cohort member, no pairing — so it takes larger batches and a
/// higher per-run cap: the table ships empty and the scaling panel reads it from day one, so
/// the sooner the retained history drains, the sooner the panel counts every game again.
/// </summary>
public class ScalingAggregationOptions : MatchFoldOptions, IIngestorOptions
{
    public const string SectionName = "ScalingAggregation";

    public ScalingAggregationOptions()
    {
        MatchBatchSize = 1000;
        MaxMatchesPerRun = 100000;
    }

    static string IIngestorOptions.Section => SectionName;
}
