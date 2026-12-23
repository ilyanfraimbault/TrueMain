using Microsoft.Extensions.Caching.Memory;

namespace TrueMain.Services;

/// <summary>
/// A parameterless read as its callers get it: the cached, single-flighted
/// <see cref="WarmPayload{T}"/>, which only this type and the background refresher compute.
/// Registered with <c>AddWarmCachedRead</c>, one per payload type.
/// </summary>
public sealed class WarmCachedRead<T>
    where T : class
{
    private readonly WarmPayload<T> _payload;
    private readonly Func<Task<T>> _compute;
    private readonly IMemoryCache _cache;
    private readonly TimeProvider _clock;
    private readonly bool _ownerAwaitsToCompletion;

    /// <summary>Built by <c>AddWarmCachedRead</c> over the uncached read.</summary>
    /// <param name="payload">The key, TTL and failure backoff the read is cached under.</param>
    /// <param name="compute">
    /// The uncached read. Called with no caller's token: the pass is shared, so a tab closing
    /// mid-pass must not cancel it for the others, and its result is cached instead of lost.
    /// </param>
    /// <param name="cache">The shared response cache.</param>
    /// <param name="clock">The host clock.</param>
    /// <param name="ownerAwaitsToCompletion">
    /// Set when <paramref name="compute"/> borrows the calling request's scope (a request-scoped
    /// <c>DbContext</c>), so the request that started the pass must outlive it
    /// (see <see cref="RequestCoalescer{TValue}"/>).
    /// </param>
    internal WarmCachedRead(
        WarmPayload<T> payload,
        Func<Task<T>> compute,
        IMemoryCache cache,
        TimeProvider clock,
        bool ownerAwaitsToCompletion)
    {
        _payload = payload;
        _compute = compute;
        _cache = cache;
        _clock = clock;
        _ownerAwaitsToCompletion = ownerAwaitsToCompletion;
    }

    public Task<T> GetAsync(CancellationToken ct)
        => _payload.GetAsync(_cache, _compute, _clock, ct, _ownerAwaitsToCompletion);
}
