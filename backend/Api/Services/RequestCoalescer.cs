using System.Collections.Concurrent;

namespace TrueMain.Services;

/// <summary>
/// Single-flight for expensive read paths: concurrent callers asking for the same key share one
/// in-flight computation instead of each running their own.
/// </summary>
/// <remarks>
/// <para>
/// A cache protects steady state, but when a value expires every concurrent caller misses at
/// once and starts the same scan; the dedication ranking, which scores the whole eligible
/// population, is the sharp case.
/// </para>
/// <para>
/// Not a lock: a per-key lock would serialise the callers and still run the work N times whenever
/// the result cannot be cached (the ranking cache rejects oversized entries). Sharing the
/// <see cref="Task{TResult}"/> gives every waiter one pass's result, cached or not.
/// </para>
/// <para>
/// Cancellation is per caller: the shared work runs detached from any request's token, so a
/// caller who walks away cannot cancel the pass the others wait on, and each caller still returns
/// promptly on its own cancellation. The work must therefore be bounded by itself.
/// </para>
/// </remarks>
internal sealed class RequestCoalescer<TValue>
{
    private readonly ConcurrentDictionary<string, Lazy<Task<TValue>>> _inFlight = new(StringComparer.Ordinal);

    /// <summary>
    /// Runs <paramref name="factory"/> for <paramref name="key"/>, or joins the pass already running
    /// for it.
    /// </summary>
    /// <param name="key">Identifies the computation; callers sharing a key share a pass.</param>
    /// <param name="factory">
    /// The work. Invoked at most once per concurrent group, and never with a caller's token.
    /// </param>
    /// <param name="ct">The calling request's token. Abandons the wait, not the work.</param>
    /// <param name="ownerAwaitsToCompletion">
    /// When set, the caller that started the pass ignores its own token and waits for the result;
    /// only joiners can walk away. For work borrowing something scoped to the owning request, such as
    /// its <c>DbContext</c>: an owner that left would dispose its scope and kill the shared pass for
    /// every joiner. The cost is one aborted request's continuation living until the work finishes.
    /// Leave it off when the factory owns everything it touches.
    /// </param>
    public async Task<TValue> GetOrJoinAsync(
        string key,
        Func<Task<TValue>> factory,
        CancellationToken ct,
        bool ownerAwaitsToCompletion = false)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(factory);

        // Allocated before the lookup so the dictionary decides the winner, not a factory delegate
        // ConcurrentDictionary may run twice. The loser's Lazy is never read, so it never starts work.
        var candidate = new Lazy<Task<TValue>>(factory, LazyThreadSafetyMode.ExecutionAndPublication);
        var inFlight = _inFlight.GetOrAdd(key, candidate);

        if (ReferenceEquals(inFlight, candidate))
        {
            // Only the installer removes the entry, by (key, value), so it can never evict a later group's
            // pass. On completion rather than in the callers' finally: if every waiter cancels, the entry
            // would otherwise be stranded for ever.
            _ = inFlight.Value.ContinueWith(
                _ => _inFlight.TryRemove(new KeyValuePair<string, Lazy<Task<TValue>>>(key, candidate)),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            if (ownerAwaitsToCompletion)
            {
                return await inFlight.Value;
            }
        }

        return await inFlight.Value.WaitAsync(ct);
    }

    /// <summary>Passes currently in flight. For tests and diagnostics.</summary>
    public int InFlightCount => _inFlight.Count;
}
