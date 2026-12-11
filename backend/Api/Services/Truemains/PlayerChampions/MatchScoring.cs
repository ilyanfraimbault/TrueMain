using Core.Lol.Performance;

namespace TrueMain.Services.Truemains.PlayerChampions;

/// <summary>
/// Scores and ranks every participant of one match from the inputs
/// <see cref="PerformanceInputs.BuildMatchInputs"/> built: the score, placement, MVP and ACE
/// the match feed, the detail page and the player-scoped champion panel all read. One place,
/// for the same reason as the input builder: a row that says MVP and a detail panel that
/// disagrees must not be representable.
/// </summary>
public static class MatchScoring
{
    /// <summary>Ranks the match, keyed by participant id.</summary>
    /// <param name="built">Every participant of the match with its scoring input.</param>
    public static IReadOnlyDictionary<int, MatchPerformancePlacement> Rank(
        IEnumerable<(ScoredParticipant Participant, PerformanceScoreInput Input)> built)
        => MatchPerformanceRanker.Rank(built.Select(b => new MatchPerformanceEntry
        {
            ParticipantId = b.Participant.ParticipantId,
            Win = b.Participant.Win,
            Score = PerformanceScore.Compute(b.Input),
            Kills = b.Participant.Kills,
            Deaths = b.Participant.Deaths,
            Assists = b.Participant.Assists,
        }));
}
