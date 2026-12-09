using AwesomeAssertions;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.DataQuality;

namespace TrueMain.UnitTests;

public sealed class DetectorCardsTests
{
    [Fact]
    public void MissingPlatformRows_LabelsATrackedPlatformWithNoMatch_AsAFinding()
    {
        // #2727: zero matches is measured. Without a label the panel printed its "not
        // measured" fallback, which belongs to the rows nothing could read.
        var rows = DetectorCards.MissingPlatformRows(["EUW1", "KR", "NA1"], ["EUW1"], "note").ToList();

        rows.Select(row => row.Label).Should().Equal("KR", "NA1");
        rows.Should().AllSatisfy(row =>
        {
            row.Status.Should().Be(DetectorStatus.Unknown);
            row.ValueLabel.Should().Be("no match yet");
        });
    }
}
