using TrueMain.Options;
using TrueMain.ReadModels.Champions;

namespace TrueMain.Services.Champions.Scopes;

/// <summary>
/// Cuts the champion directory down to each champion's dominant lanes.
/// </summary>
/// <remarks>
/// <para>
/// A scope row exists per <c>(champion, lane)</c> the population played, and champions flex, so
/// the raw list answers "which pairs exist" instead of "which champions are strong", the extra
/// lines being off-role noise.
/// </para>
/// <para>
/// A champion's most-played lane is always kept, and its next lanes only if they carry
/// <see cref="ChampionsListOptions.MinSecondaryLanePlayRate"/> of its games, up to
/// <see cref="ChampionsListOptions.MaxLanesPerChampion"/>. Keeping the top lane unconditionally
/// stops a genuine five-lane flex from disappearing from the list.
/// </para>
/// <para>
/// Runs before tiering, since the tier is a percentile within a lane and off-role lines would rank
/// champions against picks nobody plays there; and after the
/// <see cref="ChampionsListOptions.MinSampleGames"/> floor, so a lane under it cannot take a slot.
/// <c>LanePlayRate</c> stays a share of the champion's games in every lane, dropped ones included,
/// so the remaining lanes do not inflate toward 100%.
/// </para>
/// </remarks>
public static class ChampionDominantLaneFilter
{
    /// <summary>
    /// <paramref name="summaries"/> with each champion reduced to its dominant lanes, in input order.
    /// Ranked by games desc then lane name, so ties resolve the same on every request: the cached
    /// payload must not reshuffle between identical requests.
    /// </summary>
    public static IReadOnlyList<ChampionSummaryReadModel> KeepDominantLanes(
        IReadOnlyList<ChampionSummaryReadModel> summaries, ChampionsListOptions options)
    {
        if (options.MaxLanesPerChampion <= 0 || summaries.Count == 0)
        {
            return summaries;
        }

        var kept = new HashSet<(int ChampionId, string Position)>();

        foreach (var champion in summaries.GroupBy(summary => summary.ChampionId))
        {
            var lanes = champion
                .OrderByDescending(summary => summary.Games)
                .ThenBy(summary => summary.Position, StringComparer.Ordinal)
                .ToList();

            for (var rank = 0; rank < lanes.Count && rank < options.MaxLanesPerChampion; rank++)
            {
                // Rank 0 is kept whatever its share, so no champion leaves the list; other lanes earn their slot.
                if (rank > 0 && lanes[rank].LanePlayRate < options.MinSecondaryLanePlayRate)
                {
                    break;
                }

                kept.Add((lanes[rank].ChampionId, lanes[rank].Position));
            }
        }

        return summaries
            .Where(summary => kept.Contains((summary.ChampionId, summary.Position)))
            .ToList();
    }
}
