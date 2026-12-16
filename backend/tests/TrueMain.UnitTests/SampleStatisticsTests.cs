using AwesomeAssertions;
using TrueMain.Services.Ops;

namespace TrueMain.UnitTests;

public sealed class SampleStatisticsTests
{
    [Theory]
    [InlineData(new double[] { 5 }, 5)]
    [InlineData(new double[] { 3, 1, 2 }, 2)]
    [InlineData(new double[] { 4, 1, 3, 2 }, 2.5)]
    [InlineData(new double[] { 10, 21 }, 15.5)]
    public void Median_TakesTheMiddleOrTheMeanOfTheTwoMiddles(double[] values, double expected)
        => SampleStatistics.Median(values).Should().Be(expected);

    [Fact]
    public void Median_ReportsNothingToCompareAgainst_RatherThanZero()
        => SampleStatistics.Median([]).Should().BeNull();
}
