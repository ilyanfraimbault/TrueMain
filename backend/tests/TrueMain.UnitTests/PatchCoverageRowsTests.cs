using AwesomeAssertions;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Coverage;

namespace TrueMain.UnitTests;

/// <summary>
/// The patch-coverage headline names the patch the directory serves, so what these tests pin is
/// that every newer patch the site is not on yet is labelled with why, never left to read as served.
/// </summary>
public sealed class PatchCoverageRowsTests
{
    [Fact]
    public void BuildHeadline_LabelsAnAggregatedPatchBelowTheServableBar()
    {
        PatchCoverageRowReadModel[] rows =
        [
            Row("16.15", PatchVerdict.Thin, linesPastFloor: 3),
            Row("16.14", PatchVerdict.Servable, linesPastFloor: 120, isCurrent: true)
        ];

        var headline = PatchCoverageRows.BuildHeadline(rows, minServableLines: 50);

        headline.Should().StartWith("current headline.");
        headline.Should().Contain("Patch 16.15 is aggregated, but only 3 of its lines clear the floor");
        headline.Should().Contain("short of the 50");
        headline.Should().Contain("still serving 16.14");
    }

    [Fact]
    public void BuildHeadline_NamesBothAnUnaggregatedAndAnUnservedNewerPatch()
    {
        PatchCoverageRowReadModel[] rows =
        [
            Row("16.16", PatchVerdict.NotAggregated, matches: 5),
            Row("16.15", PatchVerdict.Thin, linesPastFloor: 3),
            Row("16.14", PatchVerdict.Servable, linesPastFloor: 120, isCurrent: true)
        ];

        var headline = PatchCoverageRows.BuildHeadline(rows, minServableLines: 50);

        headline.Should().Contain("Patch 16.16 has 5 ingested match(es) and no aggregate row");
        headline.Should().Contain("Patch 16.15 is aggregated");
    }

    [Fact]
    public void BuildHeadline_DoesNotBlameTheBar_WhenTheUnservedPatchClearsIt()
    {
        // The directory can decline a patch for another reason (its builds purged); claiming it fell
        // short of a bar it clears would send an operator after the wrong cause.
        PatchCoverageRowReadModel[] rows =
        [
            Row("16.15", PatchVerdict.Servable, linesPastFloor: 80),
            Row("16.14", PatchVerdict.Servable, linesPastFloor: 120, isCurrent: true)
        ];

        var headline = PatchCoverageRows.BuildHeadline(rows, minServableLines: 50);

        headline.Should().Contain("Patch 16.15 is aggregated, and the directory still resolves to 16.14.");
        headline.Should().NotContain("short of");
    }

    [Fact]
    public void BuildHeadline_AddsNothing_WhenTheServedPatchIsTheNewest()
    {
        PatchCoverageRowReadModel[] rows =
        [
            Row("16.15", PatchVerdict.Thin, linesPastFloor: 3, isCurrent: true),
            Row("16.14", PatchVerdict.Servable, linesPastFloor: 120)
        ];

        PatchCoverageRows.BuildHeadline(rows, minServableLines: 50).Should().Be("current headline.");
    }

    [Fact]
    public void BuildHeadline_SaysNothingIsServed_WithoutACurrentPatch()
    {
        PatchCoverageRowReadModel[] rows = [Row("16.16", PatchVerdict.NotAggregated, matches: 5)];

        PatchCoverageRows.BuildHeadline(rows, minServableLines: 50)
            .Should().Contain("no patch is servable");
    }

    private static PatchCoverageRowReadModel Row(
        string patch,
        PatchVerdict verdict,
        long linesPastFloor = 0,
        long matches = 0,
        bool isCurrent = false) => new()
    {
        Patch = patch,
        Verdict = verdict,
        LinesPastFloor = linesPastFloor,
        Matches = matches,
        IsCurrent = isCurrent,
        Headline = isCurrent ? "current headline." : $"{patch} headline."
    };
}
