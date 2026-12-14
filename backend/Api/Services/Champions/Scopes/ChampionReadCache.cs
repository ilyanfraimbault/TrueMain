using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using TrueMain.Services.Champions.Warmup;

namespace TrueMain.Services.Champions.Scopes;

/// <summary>
/// Cache + single-flight for the champion reads, keyed by aggregation version.
/// See <see cref="ChampionReadCache"/> for why the two are one thing.
/// </summary>
public interface IChampionReadCache
{
    /// <summary>
    /// Returns the cached answer for <paramref name="key"/>, joins the pass already computing it, or
    /// runs <paramref name="compute"/> once on behalf of everyone waiting.
    /// </summary>
    /// <param name="key">
    /// Must carry every input that changes the answer: champion, lane, patch, elo bracket,
    /// population. The implementation adds the aggregation version; callers add no timestamp.
    /// </param>
    /// <param name="compute">
    /// The read. Invoked at most once per concurrent group, with a token that is never a single
    /// caller's: the result is shared, so one request walking away must not cancel it for the others.
    /// </param>
    /// <param name="ct">The calling request's token.</param>
    /// <param name="size">
    /// What the entry charges against the shared cache's <c>SizeLimit</c>: one unit is roughly one
    /// response.
    /// </param>
    /// <param name="failureBackoff">
    /// When set, a failed read is not run again for this long, whatever the version: callers get a
    /// <see cref="ReadBackoffException"/> at once (see <see cref="FailureBackoff"/>). For reads too
    /// long to repeat.
    /// </param>
    Task<T> GetOrComputeAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> compute,
        CancellationToken ct,
        int size = 1,
        TimeSpan? failureBackoff = null);
}

/// <summary>
/// The one way a champion read answers a request: from the shared cache, from the pass someone
/// else is already running, or once, for everybody, from Postgres.
/// </summary>
/// <remarks>
/// <para>
/// One entry point, so a new read cannot forget half of it: a cache without single-flight turns
/// each expiry into a stampede of identical scans, and single-flight without a cache re-runs the
/// pass for the next visitor. It also guarantees the entry carries a <c>Size</c>, without which
/// the size-limited shared cache silently drops it (see <see cref="ApiCache"/>).
/// <c>ChampionReadCacheRegistrationTests</c> pins that every champion query service takes this
/// and not a raw <c>IMemoryCache</c>.
/// </para>
/// <para>
/// Keyed by aggregation version, not by a clock: the aggregate tables only change when the
/// ingestor rewrites them, so entries live until it publishes new numbers.
/// </para>
/// <para>
/// The live folds (trio synergies, the live matchup branch, mains comparison, the composition
/// selection) read <c>match_participants</c>, which moves with match ingestion, a lane the
/// version does not track. For them <see cref="AbsoluteBackstop"/> is the freshness bound:
/// bounded staleness on the slowest cold reads, never a wrong answer.
/// </para>
/// <para>
/// With the warm-up on, a reader's version is the published one, or the first pass's until one
/// publishes, not the stamp: see <see cref="ChampionReadVersion"/>.
/// </para>
/// </remarks>
public sealed class ChampionReadCache(
    IChampionAggregationStamp stamp,
    IMemoryCache cache,
    ChampionReadVersion version) : IChampionReadCache
{
    /// <summary>Cache key holding the current aggregation version token.</summary>
    internal const string VersionCacheKey = "champions:aggregation-version";

    /// <summary>
    /// How long the version token itself is trusted. Single-flighted, it costs at most one
    /// <c>max()</c> over <c>champion_aggregate_scopes</c> per interval whatever the traffic, and a
    /// finished aggregation cycle goes unnoticed no longer than that.
    /// </summary>
    internal static readonly TimeSpan VersionTtl = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Upper bound on how long one cached answer may live, regardless of version.
    /// </summary>
    internal static readonly TimeSpan AbsoluteBackstop = TimeSpan.FromMinutes(30);

    /// <summary>The token used when nothing has been aggregated yet.</summary>
    internal const string EmptyVersion = "none";

    /// <inheritdoc />
    public async Task<T> GetOrComputeAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> compute,
        CancellationToken ct,
        int size = 1,
        TimeSpan? failureBackoff = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(compute);

        return await cache.GetOrComputeAsync(
            ComposeKey(await GetAggregationVersionAsync(ct), key),
            version.EntryLifetime(AbsoluteBackstop),
            compute,
            ct,
            size,
            failureBackoff is { } window ? new ReadBackoff(window, key) : null);
    }

    /// <summary>
    /// The key a read is stored under: the caller's, stamped with the aggregation version, so new
    /// aggregates retire every entry at once without enumerating or evicting them.
    /// </summary>
    internal static string ComposeKey(string version, string key) => $"{key}@v{version}";

    /// <summary>
    /// A token that changes exactly when the ingestor's aggregation lane publishes new
    /// numbers: the newest <c>AggregatedAtUtc</c> over <c>champion_aggregate_scopes</c>,
    /// which the pattern aggregation stamps on every scope it writes.
    /// </summary>
    private async Task<string> GetAggregationVersionAsync(CancellationToken ct)
    {
        if (version.Current is { } pinned)
        {
            return pinned;
        }

        return await cache.GetOrComputeAsync(
            VersionCacheKey,
            VersionTtl,
            async token => await stamp.GetLatestAsync(token) is { } aggregatedAt
                ? aggregatedAt.Ticks.ToString(CultureInfo.InvariantCulture)
                : EmptyVersion,
            ct);
    }
}
