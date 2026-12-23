using Microsoft.Extensions.Caching.Memory;

namespace TrueMain.Services;

/// <summary>
/// One parameterless cockpit payload kept warm: cached, single-flighted, served stale while a
/// background pass revalidates it, and kept at its last good value when that pass fails.
/// </summary>
/// <remarks>
/// <para>
/// A value younger than <see cref="Ttl"/> is fresh. An older one is still served at once (its
/// payload carries its computed-at time, which the admin prints, so it never passes as live), and
/// the <c>CockpitCacheRefresher</c> recomputes it within a tick because the read marked it
/// wanted. Only a missing value (never computed, or unread for
/// <see cref="WarmPayloadRetention.Value"/>) makes the caller wait.
/// </para>
/// <para>
/// The request path and the refresher share one <see cref="RequestCoalescer{TValue}"/> key, so a
/// cold request and a refresh run one pass. A failed pass opens the <see cref="FailureBackoff"/>
/// window under the same key and leaves the previous value in place.
/// </para>
/// <para>
/// The state lives in the shared <see cref="IMemoryCache"/> (one sized entry, see
/// <see cref="ApiCache"/>), so an instance is a stateless descriptor that can be static.
/// </para>
/// </remarks>
internal sealed class WarmPayload<T>(string key, TimeSpan ttl, TimeSpan failureBackoff) : IWarmPayload
    where T : class
{
    private readonly RequestCoalescer<T> _coalescer = new();

    public string Key { get; } = key;

    public TimeSpan Ttl { get; } = ttl;

    public TimeSpan FailureBackoffWindow { get; } = failureBackoff;

    /// <summary>
    /// The payload for a request: the cached value, fresh or stale, or, when there is none, the
    /// result of <paramref name="compute"/>, joined with any pass already running.
    /// </summary>
    /// <remarks>
    /// <c>ownerAwaitsToCompletion</c> is <see cref="RequestCoalescer{TValue}.GetOrJoinAsync"/>'s: set it
    /// when <paramref name="compute"/> borrows the calling request's scope.
    /// </remarks>
    public async Task<T> GetAsync(
        IMemoryCache cache,
        Func<Task<T>> compute,
        TimeProvider clock,
        CancellationToken ct,
        bool ownerAwaitsToCompletion)
    {
        var now = clock.GetUtcNow();
        if (TryGetEntry(cache, out var entry))
        {
            entry.MarkRead(now);
            return entry.Value;
        }

        return await _coalescer.GetOrJoinAsync(
            Key,
            async () =>
            {
                // Re-check under the coalescer: this caller may have queued behind a pass
                // that has since finished and cached its answer.
                if (TryGetEntry(cache, out var justStored))
                {
                    return justStored.Value;
                }

                return await ComputeAndStoreAsync(cache, compute, clock);
            },
            ct,
            ownerAwaitsToCompletion);
    }

    /// <summary>
    /// Recomputes the payload whatever its age and stores it, or joins the pass already
    /// running. A failure leaves the cached value untouched and opens the backoff window.
    /// </summary>
    public Task<T> RefreshAsync(IMemoryCache cache, Func<Task<T>> compute, TimeProvider clock)
        => _coalescer.GetOrJoinAsync(
            Key,
            () => ComputeAndStoreAsync(cache, compute, clock),
            CancellationToken.None,
            ownerAwaitsToCompletion: true);

    /// <summary>
    /// The payload for a background consumer that is not a reader (the health alerter): the cached
    /// value while fresh, else a new computation stored for the next reader, without marking the
    /// payload read.
    /// </summary>
    /// <remarks>
    /// A read keeps the refresher recomputing the payload for its whole idle window, so a consumer
    /// polling through <see cref="GetAsync"/> would keep it recomputed all day with nobody looking.
    /// Here it costs one computation per call at most, none while an open cockpit keeps it fresh.
    /// </remarks>
    public Task<T> GetUnreadAsync(IMemoryCache cache, Func<Task<T>> compute, TimeProvider clock)
    {
        if (TryGetFresh(cache, clock, out var fresh))
        {
            return Task.FromResult(fresh);
        }

        return _coalescer.GetOrJoinAsync(
            Key,
            async () => TryGetFresh(cache, clock, out var justStored)
                ? justStored
                : await ComputeAndStoreAsync(cache, compute, clock, countsAsRead: false),
            CancellationToken.None,
            ownerAwaitsToCompletion: true);
    }

    /// <summary>
    /// The cached value, fresh or stale, or null; never computed, never waited for. Not a read: a
    /// glance such as the admin sidebar's must not keep the refresher recomputing a payload nobody
    /// has open.
    /// </summary>
    public T? PeekValue(IMemoryCache cache) => TryGetEntry(cache, out var entry) ? entry.Value : null;

    public WarmPayloadState? Peek(IMemoryCache cache)
        => TryGetEntry(cache, out var entry)
            ? new WarmPayloadState(entry.ComputedAtUtc, entry.LastReadAtUtc)
            : null;

    public bool IsBackingOff(IMemoryCache cache) => FailureBackoff.IsOpen(cache, Key);

    private async Task<T> ComputeAndStoreAsync(
        IMemoryCache cache,
        Func<Task<T>> compute,
        TimeProvider clock,
        bool countsAsRead = true)
    {
        var computed = await FailureBackoff.RunAsync(cache, Key, FailureBackoffWindow, compute, clock);
        var now = clock.GetUtcNow();

        // A refresh keeps the payload's read time: the refresher is not a reader, or an unread payload
        // would keep itself warm for ever. A first value stored by a non-reader starts as never read.
        var lastReadAt = TryGetEntry(cache, out var previous)
            ? previous.LastReadAtUtc
            : countsAsRead ? now : DateTimeOffset.MinValue;
        cache.Store(Key, new Entry(computed, now, lastReadAt), WarmPayloadRetention.Value);
        return computed;
    }

    private bool TryGetFresh(IMemoryCache cache, TimeProvider clock, out T value)
    {
        if (TryGetEntry(cache, out var entry) && clock.GetUtcNow() - entry.ComputedAtUtc < Ttl)
        {
            value = entry.Value;
            return true;
        }

        value = null!;
        return false;
    }

    private bool TryGetEntry(IMemoryCache cache, out Entry entry)
    {
        if (cache.TryGetValue(Key, out Entry? found) && found is not null)
        {
            entry = found;
            return true;
        }

        entry = null!;
        return false;
    }

    private sealed class Entry(T value, DateTimeOffset computedAtUtc, DateTimeOffset lastReadAtUtc)
    {
        private long _lastReadAtTicks = lastReadAtUtc.UtcTicks;

        public T Value { get; } = value;

        public DateTimeOffset ComputedAtUtc { get; } = computedAtUtc;

        public DateTimeOffset LastReadAtUtc
            => new(Interlocked.Read(ref _lastReadAtTicks), TimeSpan.Zero);

        public void MarkRead(DateTimeOffset now) => Interlocked.Exchange(ref _lastReadAtTicks, now.UtcTicks);
    }
}

/// <summary>The scheduling view of a <see cref="WarmPayload{T}"/>, independent of its payload type.</summary>
internal interface IWarmPayload
{
    string Key { get; }

    TimeSpan Ttl { get; }

    /// <summary>When the cached value was computed and last read, or null when there is none.</summary>
    WarmPayloadState? Peek(IMemoryCache cache);

    /// <summary>Whether the last pass failed within its backoff window.</summary>
    bool IsBackingOff(IMemoryCache cache);
}

internal sealed record WarmPayloadState(DateTimeOffset ComputedAtUtc, DateTimeOffset LastReadAtUtc);

/// <summary>
/// The retention every <see cref="WarmPayload{T}"/> shares, outside the generic type so it is one
/// value rather than one static per closed type.
/// </summary>
internal static class WarmPayloadRetention
{
    /// <summary>
    /// How long a value is kept, and served stale, after its last computation: long enough that the
    /// first visit after an idle night still reads one instantly.
    /// </summary>
    public static readonly TimeSpan Value = TimeSpan.FromHours(24);
}
