using AwesomeAssertions;
using Core.Lol.ItemContext;

namespace TrueMain.UnitTests;

/// <summary>
/// The two-proportion test behind a situational verdict.
/// </summary>
public sealed class ItemContextMathTests
{
    [Fact]
    public void ZIsPositiveWhenTheFirstRateIsHigher_AndNegativeWhenItIsLower()
    {
        ItemContextMath.TwoProportionZ(620, 1000, 210, 1000).Should().BePositive();
        ItemContextMath.TwoProportionZ(210, 1000, 620, 1000).Should().BeNegative();
    }

    /// <summary>The 95% two-sided edge, the |z| the verdict builder is configured with.</summary>
    private const double NinetyFivePercentZ = 1.96;

    [Fact]
    public void ALargeGapOnALargeSampleIsSignificant()
        => Math.Abs(ItemContextMath.TwoProportionZ(620, 1000, 210, 1000)).Should().BeGreaterThanOrEqualTo(NinetyFivePercentZ);

    [Fact]
    public void TheSameGapOnAHandfulOfGamesIsNot()
        => Math.Abs(ItemContextMath.TwoProportionZ(6, 10, 2, 10)).Should().BeLessThan(NinetyFivePercentZ);

    [Fact]
    public void ATinyGapOnAHugeSampleIsSignificant_WhichIsWhyTheCallerAlsoHoldsAnAbsoluteFloor()
    {
        // 50.5% against 49.5% over 100k games each: real, and worth nothing to a reader.
        Math.Abs(ItemContextMath.TwoProportionZ(50_500, 100_000, 49_500, 100_000)).Should().BeGreaterThanOrEqualTo(NinetyFivePercentZ);
    }

    [Fact]
    public void AnEmptySampleIsNoEvidence()
    {
        ItemContextMath.TwoProportionZ(0, 0, 5, 10).Should().Be(0d);
        ItemContextMath.TwoProportionZ(5, 10, 0, 0).Should().Be(0d);
    }

    [Fact]
    public void UnanimityIsNoEvidenceEither()
    {
        // Every game in both buckets built it: the pooled rate is 1, the standard error is
        // 0, and there is nothing left for the test to measure.
        ItemContextMath.TwoProportionZ(10, 10, 20, 20).Should().Be(0d);
        ItemContextMath.TwoProportionZ(0, 10, 0, 20).Should().Be(0d);
    }
}
