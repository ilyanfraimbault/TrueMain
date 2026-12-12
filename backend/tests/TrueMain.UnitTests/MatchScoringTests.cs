using AwesomeAssertions;
using Core.Lol.Performance;
using TrueMain.Services.Truemains.PlayerChampions;

namespace TrueMain.UnitTests;

/// <summary>
/// The one scoring pass the match feed, the detail page and the player-scoped champion panel
/// share: every participant gets the score of its own input, and the ranking is the ranker's.
/// </summary>
public sealed class MatchScoringTests
{
    [Fact]
    public void Rank_ScoresEveryParticipantFromItsInputAndRanksTheMatch()
    {
        ScoredParticipant[] roster =
        [
            new(1, 100, "MIDDLE", Win: true, Kills: 9, Deaths: 1, Assists: 7, Cs: 220, DamageToChampions: 30_000, GoldEarned: 14_000, VisionScore: 25),
            new(2, 100, "TOP", Win: true, Kills: 2, Deaths: 6, Assists: 3, Cs: 150, DamageToChampions: 9_000, GoldEarned: 9_000, VisionScore: 10),
            new(3, 200, "MIDDLE", Win: false, Kills: 4, Deaths: 5, Assists: 2, Cs: 190, DamageToChampions: 17_000, GoldEarned: 11_000, VisionScore: 15),
            new(4, 200, "TOP", Win: false, Kills: 1, Deaths: 7, Assists: 1, Cs: 120, DamageToChampions: 6_000, GoldEarned: 8_000, VisionScore: 8),
        ];
        var built = PerformanceInputs.BuildMatchInputs(roster, durationSeconds: 1_800, PerformanceInputs.NoMarks);

        var placements = MatchScoring.Rank(built);

        var expected = MatchPerformanceRanker.Rank(built.Select(b => new MatchPerformanceEntry
        {
            ParticipantId = b.Participant.ParticipantId,
            Win = b.Participant.Win,
            Score = PerformanceScore.Compute(b.Input),
            Kills = b.Participant.Kills,
            Deaths = b.Participant.Deaths,
            Assists = b.Participant.Assists,
        }));
        placements.Should().BeEquivalentTo(expected);
        placements.Keys.Should().BeEquivalentTo([1, 2, 3, 4]);
        placements[1].IsMvp.Should().BeTrue();
        placements[3].IsAce.Should().BeTrue();
    }
}
