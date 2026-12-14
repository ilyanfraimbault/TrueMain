using Microsoft.Extensions.Caching.Memory;

namespace TrueMain.Services.Ops;

/// <summary>
/// Keeps the admin cockpit's cached payloads warm: each is recomputed shortly before it goes stale,
/// so an operator's click reads a value instead of paying the cold path.
/// </summary>
/// <remarks>
/// <para>
/// Only what someone reads: a payload is refreshed only while read within <see cref="IdleWindow"/>,
/// never before its first read, so an admin nobody has open costs nothing. After an idle stretch
/// the last value is served stale, with its computed-at time, while this loop catches up (see
/// <see cref="WarmPayload{T}"/>).
/// </para>
/// <para>
/// One at a time: each tick refreshes at most the most overdue payload and waits for it, so
/// refreshes never pile onto Postgres; they share the payload's single-flight with cold requests. A
/// payload whose last pass failed is skipped until its backoff closes, serving its last good value.
/// </para>
/// </remarks>
internal sealed class CockpitCacheRefresher(
    IEnumerable<WarmPayloadTarget> targets,
    IMemoryCache cache,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<CockpitCacheRefresher> logger) : BackgroundService
{
    /// <summary>How often the loop looks for a payload to refresh.</summary>
    internal static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);

    /// <summary>A payload not read for this long is no longer refreshed.</summary>
    internal static readonly TimeSpan IdleWindow = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Share of its TTL a value may reach before it is refreshed: early enough for the refresh to land
    /// before it goes stale, with a tick to spare on the shortest cockpit TTL.
    /// </summary>
    internal const double RefreshAtTtlFraction = 0.75;

    private readonly IReadOnlyList<WarmPayloadTarget> _targets = [.. targets];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(TickInterval, clock, stoppingToken);
                await RefreshNextAsync();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutting down.
        }
    }

    /// <summary>
    /// Refreshes the most overdue payload that is due, if any, and returns its key.
    /// Not cancellable: the pass borrows a scope this method owns, and every query in it is
    /// bounded by the command timeout.
    /// </summary>
    internal async Task<string?> RefreshNextAsync()
    {
        var target = NextDue(clock.GetUtcNow());
        if (target is null)
        {
            return null;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await target.RefreshAsync(scope.ServiceProvider);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The cached value stays as it was and the backoff window holds the next try.
            logger.LogWarning(ex, "Background refresh of {CacheKey} failed; its last value stays served", target.Payload.Key);
        }

        return target.Payload.Key;
    }

    private WarmPayloadTarget? NextDue(DateTimeOffset now)
    {
        WarmPayloadTarget? mostOverdue = null;
        var highestAgeRatio = 0d;
        foreach (var target in _targets)
        {
            var state = target.Payload.Peek(cache);
            if (state is null || now - state.LastReadAtUtc > IdleWindow || target.Payload.IsBackingOff(cache))
            {
                continue;
            }

            var ageRatio = (now - state.ComputedAtUtc) / target.Payload.Ttl;
            if (ageRatio >= RefreshAtTtlFraction && ageRatio > highestAgeRatio)
            {
                mostOverdue = target;
                highestAgeRatio = ageRatio;
            }
        }

        return mostOverdue;
    }
}

/// <summary>A payload the <see cref="CockpitCacheRefresher"/> keeps warm, and how to recompute it in a scope.</summary>
internal sealed record WarmPayloadTarget(IWarmPayload Payload, Func<IServiceProvider, Task> RefreshAsync);
