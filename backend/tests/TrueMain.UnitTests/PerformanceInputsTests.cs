using AwesomeAssertions;
using Core.Lol.Performance;
using TrueMain.Services.Truemains.Identity;
using TrueMain.Services.Truemains.Leaderboard;
using TrueMain.Services.Truemains.Matches;
using TrueMain.Services.Truemains.PlayerChampions;
using TrueMain.Services.Truemains.Profile;

namespace TrueMain.UnitTests;

/// <summary>
/// The glue that turns stored timeline rows into the timeline-derived
/// input of <see cref="PerformanceScore"/>. Shared by every scoring surface,
/// so its "missing means dropped, not zero" contract is pinned here once.
/// </summary>
public sealed class PerformanceInputsTests
{
    private const int BlueTeamId = 100;

    private static Dictionary<(int ParticipantId, int Minute), TimelineMark> Marks(
        params TimelineMark[] marks)
        => marks.ToDictionary(m => (m.ParticipantId, m.Minute));

    [Fact]
    public void BuildLaneLeads_EmitsOneEntryPerMarkBothSidesCover()
    {
        var marks = Marks(
            new TimelineMark(1, 10, Cs: 80, Gold: 4_000, Xp: 5_000),
            new TimelineMark(6, 10, Cs: 70, Gold: 3_500, Xp: 4_800),
            new TimelineMark(1, 15, Cs: 130, Gold: 6_500, Xp: 8_000),
            new TimelineMark(6, 15, Cs: 115, Gold: 5_750, Xp: 7_250),
            // Minute 20 exists for the player only — no comparison is possible.
            new TimelineMark(1, 20, Cs: 180, Gold: 9_000, Xp: 11_000));

        var leads = PerformanceInputs.BuildLaneLeads(1, 6, marks);

        leads.Should().Equal(
            new LaneLead(10, GoldDiff: 500, CsDiff: 10, XpDiff: 200),
            new LaneLead(15, GoldDiff: 750, CsDiff: 15, XpDiff: 750));
    }

    [Fact]
    public void BuildLaneLeads_ReturnsNothingWithoutAnOpponent()
    {
        var marks = Marks(new TimelineMark(1, 15, 130, 6_500, 8_000));

        PerformanceInputs.BuildLaneLeads(1, opponentParticipantId: null, marks)
            .Should().BeEmpty();
    }

    [Fact]
    public void BuildLaneLeads_ReturnsTheMarksInAscendingMinuteOrder()
    {
        // Dictionary iteration order is not the wire order; the builder walks the
        // canonical mark list instead, so the curve is always sorted.
        var marks = Marks(
            new TimelineMark(1, 30, 300, 15_000, 19_000),
            new TimelineMark(6, 30, 280, 14_000, 18_000),
            new TimelineMark(1, 5, 35, 1_800, 2_200),
            new TimelineMark(6, 5, 30, 1_700, 2_100));

        PerformanceInputs.BuildLaneLeads(1, 6, marks)
            .Select(l => l.Minute)
            .Should().Equal(5, 30);
    }

    [Fact]
    public void FindLaneOpponent_PairsTheSingleEnemyOnTheSamePosition()
    {
        var roster = Roster(("MIDDLE", 100), ("TOP", 100), ("MIDDLE", 200), ("TOP", 200));

        PerformanceInputs.FindLaneOpponent(roster, roster[0]).Should().Be(3);
        PerformanceInputs.FindLaneOpponent(roster, roster[2]).Should().Be(1);
    }

    [Fact]
    public void FindLaneOpponent_RefusesAnAmbiguousPairing()
    {
        // Anomalous data: two enemies on one position. Taking the first would
        // make the score depend on Postgres' row order, so there is no opponent
        // and the lead components drop instead.
        var roster = Roster(("MIDDLE", 100), ("MIDDLE", 200), ("MIDDLE", 200));

        PerformanceInputs.FindLaneOpponent(roster, roster[0]).Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void FindLaneOpponent_HasNothingToPairAnUnassignedPositionWith(string? position)
    {
        var roster = Roster((position, 100), (position, 200));

        PerformanceInputs.FindLaneOpponent(roster, roster[0]).Should().BeNull();
    }

    [Fact]
    public void BuildMatchInputs_DropsTheLeadComponentsOnAnAmbiguousPairing()
    {
        // Same rosters, same snapshots — but the second has a duplicate enemy
        // MIDDLE, so the player has no opponent and grades as if there were no
        // timeline at all.
        var marks = Marks(
            new TimelineMark(1, 15, Cs: 130, Gold: 6_500, Xp: 8_000),
            new TimelineMark(2, 15, Cs: 115, Gold: 5_750, Xp: 7_250),
            new TimelineMark(3, 15, Cs: 100, Gold: 5_000, Xp: 6_500));

        var unambiguous = Roster(("MIDDLE", 100), ("MIDDLE", 200));
        var ambiguous = Roster(("MIDDLE", 100), ("MIDDLE", 200), ("MIDDLE", 200));

        LeadsOf(unambiguous, marks).Should().NotBeEmpty();
        LeadsOf(ambiguous, marks).Should().BeEmpty();
    }

    [Fact]
    public void GroupMarks_KeysEachMatchsMarksByParticipantAndMinute()
    {
        var blueAt10 = new TimelineMark(1, 10, Cs: 80, Gold: 4_000, Xp: 5_000);
        var blueAt15 = new TimelineMark(1, 15, Cs: 130, Gold: 6_500, Xp: 8_000);
        var otherMatch = new TimelineMark(1, 10, Cs: 60, Gold: 3_000, Xp: 4_000);

        var byMatch = PerformanceInputs.GroupMarks(
            [("EUW1_1", blueAt10), ("EUW1_2", otherMatch), ("EUW1_1", blueAt15)]);

        byMatch.Keys.Should().BeEquivalentTo(["EUW1_1", "EUW1_2"]);
        byMatch["EUW1_1"].Should().HaveCount(2);
        byMatch["EUW1_1"][(1, 10)].Should().Be(blueAt10);
        byMatch["EUW1_1"][(1, 15)].Should().Be(blueAt15);
        byMatch["EUW1_2"][(1, 10)].Should().Be(otherMatch);
    }

    [Fact]
    public void GroupMarks_KeepsTheFirstRowOfADuplicateMark()
    {
        var first = new TimelineMark(1, 10, Cs: 80, Gold: 4_000, Xp: 5_000);
        var duplicate = first with { Cs = 0 };

        var byMatch = PerformanceInputs.GroupMarks([("EUW1_1", first), ("EUW1_1", duplicate)]);

        byMatch["EUW1_1"].Should().ContainSingle().Which.Value.Should().Be(first);
    }

    [Fact]
    public void GroupMarks_LeavesAMatchWithoutTimelineOut()
        => PerformanceInputs.GroupMarks([]).Should().BeEmpty();

    private static IReadOnlyList<LaneLead> LeadsOf(
        IReadOnlyList<ScoredParticipant> roster,
        Dictionary<(int ParticipantId, int Minute), TimelineMark> marks)
        => PerformanceInputs
            .BuildMatchInputs(roster, durationSeconds: 1_800, marks)
            .First(b => b.Participant.ParticipantId == 1)
            .Input
            .LaneLeads;

    /// <summary>
    /// Builds a roster from (position, teamId) pairs; participant ids are 1-based
    /// in declaration order and every stat line is identical, so only the pairing
    /// varies between cases.
    /// </summary>
    private static IReadOnlyList<ScoredParticipant> Roster(params (string? Position, int TeamId)[] slots)
        => slots
            .Select((slot, index) => new ScoredParticipant(
                ParticipantId: index + 1,
                TeamId: slot.TeamId,
                TeamPosition: slot.Position,
                Win: slot.TeamId == BlueTeamId,
                Kills: 5,
                Deaths: 4,
                Assists: 6,
                Cs: 180,
                DamageToChampions: 18_000,
                GoldEarned: 12_000,
                VisionScore: 20))
            .ToList();
}
