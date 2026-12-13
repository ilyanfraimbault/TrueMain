using System.Globalization;
using TrueMain.ReadModels.Truemains;

namespace TrueMain.Services.Truemains.Profile;

/// <summary>
/// One retained game of a player, as the activity read needs it.
/// </summary>
/// <param name="MatchId">Riot match id, the day window's cell key.</param>
/// <param name="StartUtc">Game start, the only thing the calendar foldings bucket on.</param>
/// <param name="Win">Whether the player won.</param>
/// <param name="ChampionId">Champion the player was on.</param>
internal sealed record ActivityGameRow(string MatchId, DateTime StartUtc, bool Win, int ChampionId);

/// <summary>
/// The activity grid's bucketing, pure so the window boundaries are testable without a database.
/// Every folding reads the same game list, so the windows cannot disagree about one afternoon.
/// </summary>
/// <remarks>
/// <para>
/// A calendar window emits a cell for each UTC day it spans, played or not: the idle run between
/// sessions is part of the picture, and the window comes from outside (the patch's span, the last
/// seven days), so a player who skipped the patch's first week sees that week.
/// </para>
/// <para>
/// An empty day carries <c>Games = 0</c> and a <see langword="null"/> win rate; only a cell with
/// games can carry <c>0.0</c>.
/// </para>
/// <para>
/// Retention hard-deletes old match rows, so a day before it could be erased rather than idle.
/// The week and patch windows sit inside retention by construction; the month window can reach
/// its edge, so its caller clamps it to the oldest retained game.
/// </para>
/// </remarks>
internal static class TruemainActivityBuckets
{
    /// <summary>
    /// Days in the month window, today included. Not a calendar month: every window ends today and
    /// counts back, and a calendar month would open on days that have not happened yet.
    /// </summary>
    public const int MonthWindowDays = 30;

    /// <summary>Days in the week window, today included.</summary>
    public const int WeekWindowDays = 7;

    /// <summary>
    /// One cell per UTC day from <paramref name="firstDayUtc"/> through <paramref name="lastDayUtc"/>,
    /// both inclusive day starts. Days with no games are emitted; games outside the range are ignored.
    /// </summary>
    public static IReadOnlyList<TruemainActivityBucketReadModel> ByDay(
        IReadOnlyList<ActivityGameRow> games,
        DateTime firstDayUtc,
        DateTime lastDayUtc)
    {
        if (lastDayUtc < firstDayUtc)
        {
            return [];
        }

        var totals = new Dictionary<DateTime, (int Games, int Wins)>();
        foreach (var game in games)
        {
            var day = FloorToDayUtc(game.StartUtc);
            if (day < firstDayUtc || day > lastDayUtc)
            {
                continue;
            }

            var current = totals.GetValueOrDefault(day);
            totals[day] = (current.Games + 1, current.Wins + (game.Win ? 1 : 0));
        }

        var buckets = new List<TruemainActivityBucketReadModel>();
        for (var day = firstDayUtc; day <= lastDayUtc; day = day.AddDays(1))
        {
            var total = totals.GetValueOrDefault(day);
            buckets.Add(new TruemainActivityBucketReadModel
            {
                Key = FormatDayKey(day),
                StartUtc = day,
                Games = total.Games,
                Wins = total.Wins,
                // Null, not 0: an untouched day has no win rate to report.
                WinRate = RateMath.RateOrNull(total.Wins, total.Games),
            });
        }

        return buckets;
    }

    /// <summary>
    /// One cell per game on the UTC day containing <paramref name="dayUtc"/>, oldest first. Empty on
    /// a rest day, which the UI states in words.
    /// </summary>
    public static IReadOnlyList<TruemainActivityBucketReadModel> ByGame(
        IReadOnlyList<ActivityGameRow> games,
        DateTime dayUtc)
    {
        var day = FloorToDayUtc(dayUtc);

        return games
            .Where(game => FloorToDayUtc(game.StartUtc) == day)
            // The match id breaks start-time ties, so two games of the same second cannot swap places
            // between requests.
            .OrderBy(game => game.StartUtc)
            .ThenBy(game => game.MatchId, StringComparer.Ordinal)
            .Select(game => new TruemainActivityBucketReadModel
            {
                Key = game.MatchId,
                StartUtc = game.StartUtc,
                Games = 1,
                Wins = game.Win ? 1 : 0,
                // One game is a decided fact: exactly 0 or 1, never null.
                WinRate = game.Win ? 1d : 0d,
                ChampionId = game.ChampionId,
            })
            .ToList();
    }

    /// <summary>
    /// Start of the UTC calendar day containing <paramref name="instant"/>.
    /// </summary>
    /// <remarks>
    /// UTC, not viewer-local: the whole pipeline buckets on UTC, and a local grid would need a
    /// timezone parameter on a cached public read. A late game can land on the next day's cell for
    /// players far from UTC.
    /// </remarks>
    public static DateTime FloorToDayUtc(DateTime instant)
        => DateTime.SpecifyKind(instant.Date, DateTimeKind.Utc);

    /// <summary>
    /// Cell key for a calendar day: its ISO date, culture-invariant.
    /// </summary>
    private static string FormatDayKey(DateTime day)
        => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
