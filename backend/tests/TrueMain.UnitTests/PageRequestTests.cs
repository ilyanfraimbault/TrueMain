using AwesomeAssertions;
using TrueMain.Services;

namespace TrueMain.UnitTests;

/// <summary>
/// The one rule every paged listing answers an odd request with: a missing or non-positive
/// size is the listing's default, a size past its cap is the cap, a page below 1 is the first,
/// and no page is deep enough to overflow the offset.
/// </summary>
public sealed class PageRequestTests
{
    [Theory]
    // page, pageSize -> page, pageSize, skip
    [InlineData(null, null, 1, 25, 0)]
    [InlineData(3, 10, 3, 10, 20)]
    [InlineData(0, 10, 1, 10, 0)]
    [InlineData(-4, 10, 1, 10, 0)]
    [InlineData(2, 0, 2, 25, 25)]
    [InlineData(2, -1, 2, 25, 25)]
    [InlineData(2, 5000, 2, 100, 100)]
    public void Normalize_ResolvesAgainstTheListingsDefaultAndCap(
        int? page, int? pageSize, int expectedPage, int expectedPageSize, int expectedSkip)
    {
        var paging = new PageRequest(page, pageSize).Normalize(defaultSize: 25, maxSize: 100);

        paging.Page.Should().Be(expectedPage);
        paging.PageSize.Should().Be(expectedPageSize);
        paging.Take.Should().Be(expectedPageSize);
        paging.Skip.Should().Be(expectedSkip);
    }

    [Fact]
    public void Normalize_CapsThePage_SoTheSkipStaysAnInt()
    {
        var paging = new PageRequest(int.MaxValue, 100).Normalize(defaultSize: 25, maxSize: 100);

        paging.Skip.Should().BeInRange(0, int.MaxValue - 100);
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData(0, 30)]
    [InlineData(-7, 30)]
    [InlineData(7, 7)]
    [InlineData(400, 365)]
    public void WindowDays_Resolve_DefaultsAndCaps(int? requested, int expected)
        => WindowDays.Resolve(requested, defaultDays: 30, maxDays: 365).Should().Be(expected);
}
