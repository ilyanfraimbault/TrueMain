using Core.Options;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Services.Truemains.Profile;

/// <summary>
/// Read path for the profile activity grid (<c>GET /truemains/{nameTag}/activity</c>): a heatmap
/// under the LP curve, in four windows over one unit, the day.
/// </summary>
/// <remarks>
/// <para>
/// Month, patch and week draw UTC days; day, the narrowest, draws the games themselves. All four
/// fold the same rows, read once, so switching window cannot give two answers for one afternoon.
/// </para>
/// <para>
/// The schema stores no patch calendar, so the patch window is measured: the current patch is
/// the one whose first tracked game is the most recent, spanning its first game to its last.
/// Measured over every player's matches, not this player's: a day the player sat out at the
/// start of the patch must draw as idle, and a per-player bound would start the window at their
/// first game. It is one global fact every profile asks for, hence cached.
/// </para>
/// </remarks>
public sealed class TruemainActivityQueryService(
    TrueMainDbContext db,
    TruemainAccountResolver resolver,
    IMemoryCache cache,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    TimeProvider clock)
{
    /// <summary>
    /// Ceiling on the games pulled for one profile. The load is already bounded to the windows; the
    /// cap keeps an unexpectedly long patch from turning a public read into an unbounded scan.
    /// </summary>
    private const int MaxGamesScanned = 1500;

    /// <summary>
    /// How long the measured calendar bounds are held: the value is global and changes once a patch.
    /// For up to this long after a new patch's first game is ingested, the grid still draws the
    /// previous patch.
    /// </summary>
    private static readonly TimeSpan TrackedBoundsTtl = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Returns the activity grid for <paramref name="nameTag"/> (<c>gameName-tagLine</c>), or
    /// <see langword="null"/> when the name tag is malformed or no account matches (404).
    /// </summary>
    /// <remarks>
    /// A player with no retained ranked game gets empty series, a real answer about a real account.
    /// </remarks>
    public async Task<TruemainActivityReadModel?> GetAsync(string nameTag, CancellationToken ct)
    {
        var account = await resolver.ResolveAsync(nameTag, ct);
        if (account is null)
        {
            return null;
        }

        var queueId = (int)mainAnalysisOptions.Value.QueueId;
        var todayUtc = TruemainActivityBuckets.FloorToDayUtc(clock.GetUtcNow().UtcDateTime);

        var bounds = await GetTrackedBoundsAsync(queueId, ct);
        var patchFirstDay = bounds is null
            ? (DateTime?)null
            : TruemainActivityBuckets.FloorToDayUtc(bounds.PatchFirstGameUtc);

        // The earliest day any window could ask for, so the games load in one query.
        var earliestRequested = Earlier(
            todayUtc.AddDays(-(TruemainActivityBuckets.MonthWindowDays - 1)),
            patchFirstDay ?? todayUtc);
        var games = await LoadGamesSinceAsync(account.Puuid, queueId, earliestRequested, ct);

        // A game is never dropped for being newer than the clock: start times come from Riot, and a few
        // seconds of skew would otherwise lose the newest cell.
        var lastDay = games.Count == 0
            ? todayUtc
            : Later(todayUtc, TruemainActivityBuckets.FloorToDayUtc(games[0].StartUtc));

        return new TruemainActivityReadModel
        {
            Month = Series(
                ActivityMode.Month,
                patch: null,
                TruemainActivityBuckets.ByDay(
                    games,
                    MonthFirstDay(bounds, lastDay),
                    lastDay)),
            Patch = bounds is null || patchFirstDay is null
                // A database with no parseable patch yet: there is no window to draw,
                // and inventing one from this player's games would answer a different
                // question. The UI states the empty series.
                ? EmptySeries(ActivityMode.Patch, patch: null)
                : Series(
                    ActivityMode.Patch,
                    bounds.Patch,
                    TruemainActivityBuckets.ByDay(
                        games,
                        patchFirstDay.Value,
                        Later(TruemainActivityBuckets.FloorToDayUtc(bounds.PatchLastGameUtc), lastDay))),
            Week = Series(
                ActivityMode.Week,
                patch: null,
                TruemainActivityBuckets.ByDay(games, lastDay.AddDays(-(TruemainActivityBuckets.WeekWindowDays - 1)), lastDay)),
            Day = Series(
                ActivityMode.Day,
                patch: null,
                TruemainActivityBuckets.ByGame(games, lastDay)),
        };
    }

    /// <summary>
    /// First day of the month window: thirty days back, but never past the oldest game anyone still
    /// has.
    /// </summary>
    /// <remarks>
    /// Retention hard-deletes match rows after a few patches, so thirty days can reach a day where
    /// "did not queue" and "no longer stored" look the same; drawing it as idle would be a fabricated
    /// claim about the player. The grid starts later instead.
    /// </remarks>
    private static DateTime MonthFirstDay(TrackedBounds? bounds, DateTime lastDay)
    {
        var requested = lastDay.AddDays(-(TruemainActivityBuckets.MonthWindowDays - 1));
        if (bounds is null)
        {
            return requested;
        }

        return Later(requested, TruemainActivityBuckets.FloorToDayUtc(bounds.OldestGameUtc));
    }

    /// <summary>
    /// The player's ranked games from <paramref name="sinceUtc"/> on, newest first, in the tracked
    /// queue the rest of the profile counts.
    /// </summary>
    private async Task<IReadOnlyList<ActivityGameRow>> LoadGamesSinceAsync(
        string puuid,
        int queueId,
        DateTime sinceUtc,
        CancellationToken ct)
        => await (
            from participant in db.MatchParticipants.AsNoTracking()
            join match in db.Matches.AsNoTracking() on participant.MatchId equals match.Id
            where participant.Puuid == puuid
                && match.QueueId == queueId
                && match.GameStartTimeUtc >= sinceUtc
            // The match id makes the order total: games sharing a start second could otherwise enter and
            // leave the Take between two identical requests, and a reshuffled grid reads as a data change.
            orderby match.GameStartTimeUtc descending, match.Id descending
            select new ActivityGameRow(
                match.Id,
                match.GameStartTimeUtc,
                participant.Win,
                participant.ChampionId))
            .Take(MaxGamesScanned)
            .ToListAsync(ct);

    /// <summary>
    /// The calendar facts the windows are bounded by, measured over every player's matches: the
    /// current patch and its span, and the oldest game retention still holds. <see langword="null"/>
    /// when no tracked match carries a parseable patch.
    /// </summary>
    /// <remarks>
    /// One group-by over the retained patches (a handful of rows). "Current" is the patch whose first
    /// game is the most recent, so no version parsing is needed and a straggler ingested for an older
    /// patch cannot fool it. Cached even when null, so a fresh database does not re-run it on every
    /// profile view.
    /// </remarks>
    private Task<TrackedBounds?> GetTrackedBoundsAsync(int queueId, CancellationToken ct)
        => cache.GetOrComputeAsync(
            $"{nameof(TruemainActivityQueryService)}:tracked-bounds:{queueId}",
            TrackedBoundsTtl,
            token => ReadTrackedBoundsAsync(queueId, token),
            ct);

    private async Task<TrackedBounds?> ReadTrackedBoundsAsync(int queueId, CancellationToken ct)
    {
        // Anonymous projection: EF cannot translate a grouping aggregate into a record constructor, and
        // fails at query time rather than at build time.
        var rows = await db.Matches
            .AsNoTracking()
            .Where(match => match.QueueId == queueId && match.Patch != null)
            .GroupBy(match => match.Patch!)
            .Select(group => new
            {
                Patch = group.Key,
                FirstGameUtc = group.Min(match => match.GameStartTimeUtc),
                LastGameUtc = group.Max(match => match.GameStartTimeUtc),
            })
            .ToListAsync(ct);

        var current = rows.MaxBy(patch => patch.FirstGameUtc);
        return current is null
            ? null
            : new TrackedBounds(
                current.Patch,
                current.FirstGameUtc,
                current.LastGameUtc,
                rows.Min(patch => patch.FirstGameUtc));
    }

    private static TruemainActivitySeriesReadModel Series(
        ActivityMode mode,
        string? patch,
        IReadOnlyList<TruemainActivityBucketReadModel> buckets)
    {
        var games = buckets.Sum(bucket => bucket.Games);
        var wins = buckets.Sum(bucket => bucket.Wins);

        return new TruemainActivitySeriesReadModel
        {
            Mode = mode,
            Patch = patch,
            // Read off the emitted cells, so the range and the squares behind it cannot drift apart.
            CoverageFromUtc = buckets.Count == 0 ? null : buckets[0].StartUtc,
            CoverageToUtc = buckets.Count == 0 ? null : buckets[^1].StartUtc,
            Buckets = buckets,
            Games = games,
            Wins = wins,
            // Null rather than 0 on an empty window — see the read model.
            WinRate = games == 0 ? null : (double)wins / games,
        };
    }

    private static TruemainActivitySeriesReadModel EmptySeries(ActivityMode mode, string? patch)
        => Series(mode, patch, []);

    private static DateTime Later(DateTime left, DateTime right) => left > right ? left : right;

    private static DateTime Earlier(DateTime left, DateTime right) => left < right ? left : right;

    /// <summary>
    /// The current patch with the span of tracked games played on it, plus the oldest tracked game
    /// still stored: the floor no window may reach past.
    /// </summary>
    private sealed record TrackedBounds(
        string Patch,
        DateTime PatchFirstGameUtc,
        DateTime PatchLastGameUtc,
        DateTime OldestGameUtc);
}
