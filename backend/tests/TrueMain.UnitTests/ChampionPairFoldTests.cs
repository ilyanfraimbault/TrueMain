using AwesomeAssertions;
using Data.Aggregation;
using Data.Entities;
using Ingestor.Processes;
using Ingestor.Processes.Components.IncrementalFolds;

namespace TrueMain.UnitTests;

/// <summary>
/// The two sides of the pair pass over one in-memory batch: which seats each pairs with the
/// tracked one, the baselines it counts, and the per-match filter that keeps a side from
/// folding a match it has already folded.
/// </summary>
public sealed class ChampionPairFoldTests
{
    private const string Patch = "16.4";

    [Fact]
    public void Synergy_PairsTheTrackedSeatWithEachTeammateOnAnotherLane()
    {
        var counts = ChampionPairAggregationProcess.Synergy.Fold(Batch(), _ => true);

        counts.Pairs.Keys.Select(k => (k.PartnerChampionId, k.PartnerPosition))
            .Should().BeEquivalentTo([(2, "TOP"), (3, "JUNGLE"), (5, "BOTTOM")], "the duplicate MIDDLE seat is not a partner");
        counts.Pairs.Values.Should().AllSatisfy(c => (c.Games, c.Wins).Should().Be((1, 1)));
        counts.Baselines.Keys.Select(k => (k.ChampionId, k.Side))
            .Should().BeEquivalentTo([
                (1, SynergyBaselineSide.Self),
                (2, SynergyBaselineSide.Ally),
                (3, SynergyBaselineSide.Ally),
                (5, SynergyBaselineSide.Ally)
            ]);
    }

    [Fact]
    public void Opponent_PairsTheTrackedSeatWithEveryEnemy_CountingTheTrackedResult()
    {
        var counts = ChampionPairAggregationProcess.Opponent.Fold(Batch(), _ => true);

        counts.Pairs.Keys.Select(k => k.PartnerChampionId).Should().BeEquivalentTo([11, 12, 13]);
        counts.Pairs.Keys.Should().AllSatisfy(k => (k.ChampionId, k.TeamPosition, k.Patch, k.EloBracket)
            .Should().Be((1, "MIDDLE", Patch, "MASTER")));
        counts.Pairs.Values.Should().AllSatisfy(c => (c.Games, c.Wins).Should().Be((1, 1)));
        counts.Baselines.Keys.Count(k => k.Side == OpponentBaselineSide.Enemy).Should().Be(3);
        counts.Baselines.Keys.Should().ContainSingle(k => k.Side == OpponentBaselineSide.Self);
    }

    [Fact]
    public void Fold_SkipsTheMatchesTheFilterRejects()
    {
        var batch = Batch();

        ChampionPairAggregationProcess.Synergy.Fold(batch, _ => false).Pairs.Should().BeEmpty();
        ChampionPairAggregationProcess.Opponent.Fold(batch, id => id != "m1").Baselines.Should().BeEmpty();
    }

    [Fact]
    public void Fold_CountsNothingForASeatOutsideTheCohort()
    {
        var batch = Batch() with { Cohort = ChampionCohortSnapshot.Empty };

        ChampionPairAggregationProcess.Synergy.Fold(batch, _ => true).Baselines.Should().BeEmpty();
        ChampionPairAggregationProcess.Opponent.Fold(batch, _ => true).Pairs.Should().BeEmpty();
    }

    /// <summary>
    /// One match: the tracked main on champion 1 MIDDLE, teammates on TOP, JUNGLE and BOTTOM plus
    /// a second MIDDLE seat, and three enemies.
    /// </summary>
    private static PairFoldBatch Batch()
    {
        List<FoldParticipant> seats =
        [
            new("m1", 1, 1, 100, "MIDDLE", "MASTER", true),
            new("m1", 2, 2, 100, "TOP", "", true),
            new("m1", 3, 3, 100, "JUNGLE", "", true),
            new("m1", 4, 4, 100, "MIDDLE", "", true),
            new("m1", 5, 5, 100, "BOTTOM", "", true),
            new("m1", 6, 11, 200, "TOP", "", false),
            new("m1", 7, 12, 200, "MIDDLE", "", false),
            new("m1", 8, 13, 200, "UTILITY", "", false)
        ];

        var cohort = new ChampionCohortSnapshot(
            [new ChampionCohortKey("m1", 1)],
            new HashSet<string>(["m1"], StringComparer.Ordinal));

        return new PairFoldBatch(
            new Dictionary<string, string> { ["m1"] = Patch },
            cohort,
            new Dictionary<string, List<FoldParticipant>> { ["m1"] = seats });
    }
}
