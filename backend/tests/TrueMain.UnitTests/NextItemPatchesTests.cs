using TrueMain.Services.Champions.NextItem;

namespace TrueMain.UnitTests;

public class NextItemPatchesTests
{
    [Fact]
    public void TheNewestPatchIsChosenOnParsedVersions()
    {
        Assert.Equal("16.19", NextItemPatches.Newest(["16.9", "16.19", "16.10"]));
    }

    [Fact]
    public void ANewSeasonOutranksTheLastPatchesOfThePreviousOne()
    {
        Assert.Equal("17.1", NextItemPatches.Newest(["16.24", "17.1", "16.23"]));
    }

    [Fact]
    public void AValueThatDoesNotParseIsIgnored()
    {
        Assert.Equal("16.9", NextItemPatches.Newest(["not-a-patch", "16.9"]));
    }

    [Fact]
    public void NoStoredPatchMeansNoModel()
    {
        Assert.Null(NextItemPatches.Newest([]));
        Assert.Null(NextItemPatches.Newest(["garbage"]));
    }
}
