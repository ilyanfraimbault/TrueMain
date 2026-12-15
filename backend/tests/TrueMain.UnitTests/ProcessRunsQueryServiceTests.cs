using AwesomeAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Observability.Ops;
using TrueMain.Services;
using TrueMain.Services.Ops.Processes;

namespace TrueMain.UnitTests;

public sealed class ProcessRunsQueryServiceTests : IDisposable
{
    private readonly IProcessRunStore _store = Substitute.For<IProcessRunStore>();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly ProcessRunsQueryService _service;

    public ProcessRunsQueryServiceTests()
    {
        _store.QueryRunsAsync(default, default, default, default, default, default)
            .ReturnsForAnyArgs(new ProcessRunPage([], 0));
        _service = new ProcessRunsQueryService(
            _store, new ProcessRunBaselineService(_store, _cache), new FakeTimeProvider());
    }

    public void Dispose() => _cache.Dispose();

    [Fact]
    public async Task GetAsync_CapsTheRequestedPageSize_AndEchoesThePageItServed()
    {
        var since = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        var result = await _service.GetAsync(
            "  Discovery  ", "success", since, new PageRequest(3, 10_000), TestContext.Current.CancellationToken);

        await _store.Received(1).QueryRunsAsync(
            "Discovery", ProcessRunStatus.Success, since, 3, 500, Arg.Any<CancellationToken>());
        result.Page.Should().Be(3);
        result.PageSize.Should().Be(500);
        result.Total.Should().Be(0);
        result.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_WithoutPagingOrFilters_ServesTheFirstDefaultPageOfEveryRun()
    {
        var result = await _service.GetAsync(
            " ", "not-a-status", null, new PageRequest(null, null), TestContext.Current.CancellationToken);

        await _store.Received(1).QueryRunsAsync(null, null, null, 1, 100, Arg.Any<CancellationToken>());
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(100);
    }
}
