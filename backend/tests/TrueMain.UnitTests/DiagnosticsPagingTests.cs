using AwesomeAssertions;
using Observability.Logging;
using Observability.Logging.Crash;
using TrueMain.Services;
using TrueMain.Services.Ops.Diagnostics;

namespace TrueMain.UnitTests;

/// <summary>
/// The log and crash panels resolve an odd page request like every other ops listing, against
/// their own default and cap. The pager renders from the echoed page, so the response must carry
/// the normalised values even when Mongo is not configured and no row comes back.
/// </summary>
public sealed class DiagnosticsPagingTests : IDisposable
{
    // No connection string: the context is inactive and both queries answer an empty page.
    private readonly MongoLogContext _context = new(Microsoft.Extensions.Options.Options.Create(new MongoLoggingOptions()));

    public void Dispose() => _context.Dispose();

    [Theory]
    // page, pageSize -> page, pageSize
    [InlineData(null, null, 1, 50)]
    [InlineData(3, 20, 3, 20)]
    [InlineData(-4, 20, 1, 20)]
    [InlineData(2, 0, 2, 50)]
    [InlineData(2, 5000, 2, 200)]
    public async Task Logs_NormaliseThePageAgainstTheirDefaultAndCap(
        int? page, int? pageSize, int expectedPage, int expectedPageSize)
    {
        var service = new LogsQueryService(new MongoLogQuery(_context));

        var result = await service.GetAsync(
            level: null, category: null, since: null, search: null, eventType: null, process: null,
            hasException: null, new PageRequest(page, pageSize), CancellationToken.None);

        result.Page.Should().Be(expectedPage);
        result.PageSize.Should().Be(expectedPageSize);
        result.Entries.Should().BeEmpty();
        result.Total.Should().Be(0);
    }

    [Theory]
    // page, pageSize -> page, pageSize
    [InlineData(null, null, 1, 25)]
    [InlineData(3, 10, 3, 10)]
    [InlineData(0, 10, 1, 10)]
    [InlineData(2, -1, 2, 25)]
    [InlineData(2, 5000, 2, 100)]
    public async Task Crashes_NormaliseThePageAgainstTheirDefaultAndCap(
        int? page, int? pageSize, int expectedPage, int expectedPageSize)
    {
        var service = new CrashesQueryService(new CrashQuery(_context));

        var result = await service.GetAsync(
            since: null, process: null, source: null, search: null,
            new PageRequest(page, pageSize), CancellationToken.None);

        result.Page.Should().Be(expectedPage);
        result.PageSize.Should().Be(expectedPageSize);
        result.Entries.Should().BeEmpty();
        result.Total.Should().Be(0);
    }

    [Fact]
    public async Task Logs_CapTheDeepestPage_SoTheSkipCannotOverflow()
    {
        var service = new LogsQueryService(new MongoLogQuery(_context));

        var result = await service.GetAsync(
            level: null, category: null, since: null, search: null, eventType: null, process: null,
            hasException: null, new PageRequest(int.MaxValue, 200), CancellationToken.None);

        ((long)(result.Page - 1) * result.PageSize).Should().BeLessThanOrEqualTo(int.MaxValue);
    }
}
