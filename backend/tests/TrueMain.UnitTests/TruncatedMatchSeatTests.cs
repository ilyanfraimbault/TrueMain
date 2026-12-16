using AwesomeAssertions;
using Data.BuildFacts;
using Data.Entities;
using Ingestor.Processes.Components.Retention;
using TrueMain.TestKit.EntityBuilders;

namespace TrueMain.UnitTests;

/// <summary>
/// What match retention keeps of a deleted match: the seat's facts, resolved as
/// the live reads resolve them, and the two-tier window they are kept for.
/// </summary>
public sealed class TruncatedMatchSeatTests
{
    private static readonly DateTime Now = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ASeatKeepsItsLineAndCanonicalSpells_AndNoItemFactsWithoutItemData()
    {
        var participant = new MatchParticipantBuilder()
            .WithMatchId("EUW1_1")
            .WithParticipantId(3)
            .WithPuuid("puuid-3")
            .WithChampionId(103)
            .WithTeamPosition("MIDDLE")
            .WithKda(7, 2, 9)
            .WithSummonerSpells(14, 4)
            .WithPerkStyles(8100, 8200)
            .WithEloBracket("MASTER")
            .WithItems(0)
            .WithRoleBoundItem(null)
            .WithStatPerks(0, 0, 0)
            .Build();

        var seat = TruncatedSeatBuilder.Build(Match(), participant, [], itemMetadata: null);

        seat.MatchId.Should().Be("EUW1_1");
        seat.Patch.Should().Be("16.21");
        (seat.Summoner1Id, seat.Summoner2Id).Should().Be((4, 14), "the pair is stored canonical, lower id first");
        (seat.Kills, seat.Deaths, seat.Assists).Should().Be((7, 2, 9));
        seat.SkillOrderKey.Should().NotBeNull();
        seat.BuildItemIds.Should().BeEmpty("no item data: the item facts abstain rather than guess");
        seat.RunePerkIds.Should().BeEmpty();
    }

    [Fact]
    public void TheRunePageIsTheSixChosenPerks_PrimaryFirst_OrEmptyWhenIncomplete()
    {
        TruncatedPerkSelection Perk(string style, int index, int perk) => new(style, index, perk);
        var page = new[]
        {
            Perk("subStyle", 1, 8234), Perk("primaryStyle", 2, 8126), Perk("primaryStyle", 0, 8112),
            Perk("subStyle", 0, 8226), Perk("primaryStyle", 3, 8106), Perk("primaryStyle", 1, 8139),
        };

        TruncatedSeatBuilder.RunePerks(page).Should().Equal(8112, 8139, 8126, 8106, 8226, 8234);
        TruncatedSeatBuilder.RunePerks(page[..4]).Should().BeEmpty();
    }

    [Fact]
    public void AnItemIsCompletedAtTheMinuteOfItsFirstPurchase()
    {
        List<ItemEvent> events =
        [
            new() { TimestampMs = 400_000, EventType = "ITEM_PURCHASED", ItemId = 1058 },
            new() { TimestampMs = 845_000, EventType = "ITEM_PURCHASED", ItemId = 6655 },
            new() { TimestampMs = 900_000, EventType = "ITEM_SOLD", ItemId = 6655 },
            new() { TimestampMs = 1_500_000, EventType = "ITEM_PURCHASED", ItemId = 6655 },
        ];

        TruncatedSeatBuilder.CompletionMinute(events, 6655).Should().Be(14);
        TruncatedSeatBuilder.CompletionMinute(events, 3089).Should().Be(-1);
    }

    [Fact]
    public void EverySeatStaysInTheWindow_ThenOnlyTrackedOnes_ThenNone()
    {
        var (outsideWindow, expired) = TruncatedMatchRetention.Tiers(
            ["16.9", "16.19", "16.20", "16.21", "16.18", "16.17", "15.24", "junk"],
            retainedPatchCount: 4,
            trackedRetainedPatchCount: 6);

        outsideWindow.Should().Equal(["16.17", "16.9", "15.24"], "versions order them: 16.9 sorts below 16.17");
        expired.Should().Equal("15.24", "junk");
    }

    [Fact]
    public void ATrackedWindowNarrowerThanTheFullOneReadsAsTheFullOne()
    {
        var (outsideWindow, expired) = TruncatedMatchRetention.Tiers(
            ["16.21", "16.20", "16.19"], retainedPatchCount: 2, trackedRetainedPatchCount: 1);

        outsideWindow.Should().Equal("16.19");
        expired.Should().Equal("16.19");
    }

    [Fact]
    public void NoStoredPatchMeansNothingToPurge()
    {
        var (outsideWindow, expired) = TruncatedMatchRetention.Tiers([], retainedPatchCount: 4, trackedRetainedPatchCount: 8);

        outsideWindow.Should().BeEmpty();
        expired.Should().BeEmpty();
    }

    private static Match Match() => new()
    {
        Id = "EUW1_1",
        PlatformId = "EUW1",
        QueueId = 420,
        GameVersion = "16.21.1",
        GameStartTimeUtc = Now.AddDays(-40),
        GameDurationSeconds = 1800,
    };
}
