using TrueMain.Options;
using TrueMain.ReadModels.Champions;

namespace TrueMain.Services.Champions.Directory;

/// <summary>
/// The directory's last stage: stamps each row's <c>Tier</c> / <c>TierScore</c>, lane by lane,
/// through <see cref="ChampionTierCalculator"/>. Pure: only the rows the earlier stages produced.
/// </summary>
internal static class ChampionDirectoryTiering
{
    private const string Surface = ChampionSummariesQueryService.Surface;

    // One Position at a time: the calculator percentile-ranks within a lane already, but its tier
    // cutoff is a rank over whatever set it is given, so mixing positions would let a thin lane top its
    // own tiny peer group and fluke into S-tier. This is the only place a tier is computed: the tier
    // list reshapes these stamped rows, so the two endpoints cannot disagree.
    public static IReadOnlyList<ChampionSummaryReadModel> AssignTiers(
        List<ChampionSummaryReadModel> summaries, ChampionTierOptions options, ILogger logger)
    {
        var results = new ChampionTierCalculator.TierResult[summaries.Count];

        foreach (var lane in summaries
                     .Select((summary, index) => (summary, index))
                     .GroupBy(row => row.summary.Position, StringComparer.Ordinal))
        {
            var laneRows = lane.ToList();

            // Ban data is per patch, not per champion, so a lane's rows should agree on whether BanRate is
            // null. A mix means ban ingestion partly failed: the calculator degrades safely (drops the ban term
            // for the lane), but the quality drop deserves a log.
            if (laneRows.Select(row => row.summary.BanRate is null).Distinct().Count() > 1)
            {
                logger.LogWarning(
                    "{Surface} lane={Position} has a mix of null and non-null BanRate — ban ingestion likely "
                    + "partially failed for this patch; ChampionTierCalculator drops the ban term for the whole lane",
                    Surface, lane.Key);
            }

            var inputs = laneRows
                .Select(row => new ChampionTierCalculator.TierInput(
                    row.summary.Position, row.summary.Games, row.summary.Wins,
                    row.summary.PickRate, row.summary.BanRate))
                .ToList();
            var laneResults = ChampionTierCalculator.Evaluate(inputs, options);

            for (var i = 0; i < laneRows.Count; i++)
            {
                results[laneRows[i].index] = laneResults[i];
            }
        }

        for (var i = 0; i < summaries.Count; i++)
        {
            summaries[i] = summaries[i] with
            {
                Tier = results[i].Tier,
                TierScore = results[i].Score,
                ShrunkWinRate = results[i].ShrunkWinRate,
            };
        }

        // Read-only: the list is cached in the singleton IMemoryCache and shared by every request.
        return summaries.AsReadOnly();
    }
}
