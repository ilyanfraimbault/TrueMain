using AwesomeAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TrueMain.ReadModels.Ops;
using TrueMain.Services;
using TrueMain.Services.Ops;
using TrueMain.Services.Ops.DataQuality;
using TrueMain.Services.Ops.Health;

namespace TrueMain.UnitTests;

/// <summary>
/// The cockpit's warm reads (#1427, #2301–#2305): a warm call never recomputes, a burst of cold
/// calls computes once, the entry lands in the size-limited shared cache, a caller walking away
/// does not cancel the shared pass, and a failed pass is not re-run straight away.
/// </summary>
public sealed class WarmCachedReadTests
{
    [Fact]
    public async Task GetAsync_ServesTheCachedPayload_OnAWarmCall()
    {
        using var cache = SizeLimitedCache();
        var inner = new CountingInner();
        var payload = NewPayload();

        var first = await Read(payload, inner, cache).GetAsync(CancellationToken.None);
        var second = await Read(payload, inner, cache).GetAsync(CancellationToken.None);

        inner.Passes.Should().Be(1);
        second.Should().BeSameAs(first);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetAsync_ComputesOnce_ForConcurrentColdCallers(bool ownerAwaitsToCompletion)
    {
        using var cache = SizeLimitedCache();
        var inner = new CountingInner(gated: true);
        var payload = NewPayload();

        var callers = Enumerable
            .Range(0, 8)
            .Select(_ => Read(payload, inner, cache, ownerAwaitsToCompletion).GetAsync(CancellationToken.None))
            .ToList();

        inner.Release();
        var results = await Task.WhenAll(callers);

        inner.Passes.Should().Be(1);
        results.Should().AllSatisfy(result => result.Should().BeSameAs(results[0]));
    }

    [Fact]
    public async Task GetAsync_DoesNotCancelTheSharedPass_WhenTheOwnerWalksAway()
    {
        using var cache = SizeLimitedCache();
        var inner = new CountingInner(gated: true);
        var payload = NewPayload();
        using var walkAway = new CancellationTokenSource();

        var owner = Read(payload, inner, cache, ownerAwaitsToCompletion: false).GetAsync(walkAway.Token);
        await walkAway.CancelAsync();
        await FluentActions.Awaiting(() => owner).Should().ThrowAsync<OperationCanceledException>();

        inner.Release();
        var next = await Read(payload, inner, cache, ownerAwaitsToCompletion: false).GetAsync(CancellationToken.None);

        inner.Passes.Should().Be(1);
        inner.ReceivedToken.CanBeCanceled.Should().BeFalse();
        next.TrackedAccounts.Should().Be(42);
    }

    [Fact]
    public async Task GetAsync_DoesNotCancelTheSharedPass_WhenAJoinerWalksAway()
    {
        using var cache = SizeLimitedCache();
        var inner = new CountingInner(gated: true);
        var payload = NewPayload();
        using var walkAway = new CancellationTokenSource();

        var owner = Read(payload, inner, cache).GetAsync(CancellationToken.None);
        var joiner = Read(payload, inner, cache).GetAsync(walkAway.Token);

        await walkAway.CancelAsync();
        await FluentActions.Awaiting(() => joiner).Should().ThrowAsync<OperationCanceledException>();

        inner.Release();
        var result = await owner;

        inner.Passes.Should().Be(1);
        inner.ReceivedToken.CanBeCanceled.Should().BeFalse();
        (await Read(payload, inner, cache).GetAsync(CancellationToken.None)).Should().BeSameAs(result);
    }

    [Fact]
    public async Task GetAsync_DoesNotRecompute_RightAfterAFailedPass()
    {
        using var cache = SizeLimitedCache();
        var inner = new CountingInner(fails: true);
        var read = Read(NewPayload(), inner, cache);

        await FluentActions.Awaiting(() => read.GetAsync(CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => read.GetAsync(CancellationToken.None))
            .Should().ThrowAsync<ReadBackoffException>();

        inner.Passes.Should().Be(1);
    }

    [Fact]
    public void AddWarmPayload_RegistersOneRefresher_ForEveryPayload()
    {
        var services = new ServiceCollection();

        services.AddTrueMainDataQuality();
        services.AddWarmPayload(
            CockpitPayloads.DataQualityDetectors,
            _ => Task.FromResult(new DataQualityDetectorsReadModel()));

        services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(WarmPayloadTarget)).Should().Be(2);
    }

    [Fact]
    public void CockpitPayloads_EachHaveTheirOwnKey()
    {
        string[] keys =
        [
            CockpitPayloads.PipelineHealth.Key,
            CockpitPayloads.Overview.Key,
            CockpitPayloads.PatchCoverage.Key,
            CockpitPayloads.DataQualityDetectors.Key,
            CockpitPayloads.AggregationStats.Key,
        ];

        keys.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void PlanRows_ReadsThePlannerEstimate_FromAnExplainJsonPlan()
    {
        const string plan = """
            [{"Plan": {"Node Type": "Index Only Scan", "Relation Name": "matches", "Plan Rows": 242380.4, "Plan Width": 4}}]
            """;

        OverviewQueryService.PlanRows(plan).Should().Be(242_380);
    }

    private static MemoryCache SizeLimitedCache() => new(new MemoryCacheOptions { SizeLimit = 1024 });

    private static WarmPayload<OverviewReadModel> NewPayload()
        => new($"test:{Guid.NewGuid():N}", TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(30));

    private static WarmCachedRead<OverviewReadModel> Read(
        WarmPayload<OverviewReadModel> payload,
        CountingInner inner,
        IMemoryCache cache,
        bool ownerAwaitsToCompletion = true)
        => new(payload, () => inner.GetAsync(CancellationToken.None), cache, TimeProvider.System, ownerAwaitsToCompletion);

    private sealed class CountingInner(bool gated = false, bool fails = false)
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _passes;

        public int Passes => Volatile.Read(ref _passes);

        public CancellationToken ReceivedToken { get; private set; }

        public void Release() => _gate.TrySetResult();

        public async Task<OverviewReadModel> GetAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref _passes);
            ReceivedToken = ct;
            if (gated)
            {
                await _gate.Task;
            }

            if (fails)
            {
                throw new InvalidOperationException("57014: canceling statement due to statement timeout");
            }

            return new OverviewReadModel { TrackedAccounts = 42, ComputedAtUtc = DateTime.UtcNow };
        }
    }
}
