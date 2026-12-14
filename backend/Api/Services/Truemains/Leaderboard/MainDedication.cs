using Core.Truemains;
using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Truemains;

namespace TrueMain.Services.Truemains.Leaderboard;

/// <summary>
/// Loads the inputs of the dedication score (shown as the <em>Truemain score</em>) and builds the
/// read model every truemain surface shows. The single source of how a player's signature
/// champion is picked, so the profile card and the leaderboard column cannot drift, as
/// <see cref="MainPositions"/> is for lanes.
/// </summary>
/// <remarks>
/// <para>
/// The signature champion is the player's most-played main (PlayRate desc, then ChampionMatches
/// desc). Only the champion filter re-points it: the leaderboard filtered to Yasuo must rank Yasuo
/// dedication.
/// </para>
/// <para>
/// Every other filter (position, otpOnly, the ranked-games floor) decides which players are
/// eligible, never which champion they are scored on: the cell stays about the row's leading
/// champion and equal to the profile card, and the score cannot change when the sort toggles.
/// </para>
/// <para>
/// Every input lives on the signature champion's <c>main_champion_stats</c> row: the play rate
/// from main analysis, and the mastery points, rank and last-play time
/// <c>MainActivityProcess</c> reads from Riot. Unread mastery scores 0 on those parts and the
/// surface says it is pending.
/// </para>
/// <para>
/// Computed at read time: the inputs are a handful of columns, cheaper to read per request than a
/// denormalised column is to keep honest.
/// </para>
/// </remarks>
internal static class MainDedication
{
    /// <summary>
    /// Dedication for a known set of accounts. Accounts with no classified main are absent: the caller
    /// renders nothing rather than a zero.
    /// </summary>
    /// <remarks>
    /// Every surface funnels through here, so the signature champion of an account is the same
    /// whatever the caller. There is deliberately no position or otpOnly argument: neither may
    /// influence the pick.
    /// </remarks>
    /// <param name="ctx">Context to run on. Callers hydrating concurrently must pass their own short-lived context (a single DbContext is not thread-safe).</param>
    /// <param name="accountIds">Accounts to score.</param>
    /// <param name="championId">When set, score this champion instead of each account's top main.</param>
    /// <param name="nowUtc">Clock reference for the days-since-last-played figure.</param>
    /// <param name="commitmentFloor">
    /// Live <c>MainAnalysis:PlayRateFloor</c>: the play rate below which no champion is a main, where
    /// commitment reads 0.
    /// </param>
    /// <param name="ct">Request cancellation token.</param>
    public static async Task<Dictionary<Guid, DedicationReadModel>> FetchAsync(
        TrueMainDbContext ctx,
        Guid[] accountIds,
        int? championId,
        DateTime nowUtc,
        double commitmentFloor,
        CancellationToken ct)
    {
        if (accountIds.Length == 0)
        {
            return new Dictionary<Guid, DedicationReadModel>();
        }

        // DISTINCT ON collapses each account to one signature champion inside the database.
        FormattableString sql = $"""
            SELECT DISTINCT ON (a."Id")
                a."Id" AS "AccountId",
                m."ChampionId" AS "ChampionId",
                m."PlayRate" AS "PlayRate",
                m."ChampionMatches" AS "ChampionMatches",
                m."TotalMatches" AS "TotalMatches",
                m."IsOtp" AS "IsOtp",
                m."MasteryPoints" AS "MasteryPoints",
                m."MasteryRank" AS "MasteryRank",
                m."MasteryLastPlayUtc" AS "MasteryLastPlayUtc"
            FROM riot_accounts a
            JOIN main_champion_stats m
              ON m."PlatformId" = a."PlatformId" AND m."Puuid" = a."Puuid"
            WHERE a."Id" = ANY ({accountIds})
              AND m."IsMain" = true
              AND m."IsActive" = true
              AND ({championId}::int IS NULL OR m."ChampionId" = {championId})
            ORDER BY a."Id", m."PlayRate" DESC, m."ChampionMatches" DESC
            """;

        var rows = await ctx.Database.SqlQuery<DedicationRow>(sql).ToListAsync(ct);
        return rows.ToDictionary(row => row.AccountId, row => Project(row, nowUtc, commitmentFloor));
    }

    private static DedicationReadModel Project(DedicationRow row, DateTime nowUtc, double commitmentFloor)
    {
        var breakdown = DedicationScore.Compute(
            new DedicationInputs(row.PlayRate, row.MasteryPoints, row.MasteryRank),
            commitmentFloor);

        int? daysSinceLastPlayed = row.MasteryLastPlayUtc is null
            ? null
            : (int)Math.Floor(Math.Max(0d, (nowUtc - DateTime.SpecifyKind(row.MasteryLastPlayUtc.Value, DateTimeKind.Utc)).TotalDays));

        return new DedicationReadModel
        {
            Score = breakdown.Score,
            ChampionId = row.ChampionId,
            IsOtp = row.IsOtp,
            PlayRate = row.PlayRate,
            ChampionGames = row.ChampionMatches,
            RecentGames = row.TotalMatches,
            MasteryPoints = row.MasteryPoints,
            MasteryRank = row.MasteryRank,
            DaysSinceLastPlayed = daysSinceLastPlayed,
            Parts =
            [
                Part(DedicationPart.PlayRate, DedicationScore.CommitmentWeight, breakdown.Commitment),
                Part(DedicationPart.Mastery, DedicationScore.MasteryWeight, breakdown.Mastery),
                Part(DedicationPart.MasteryRank, DedicationScore.MasteryRankWeight, breakdown.MasteryRank),
            ],
        };
    }

    private static DedicationPartReadModel Part(DedicationPart key, double weight, double component)
        => new() { Key = key, Points = 100d * weight * component, MaxPoints = 100d * weight };

    // Mastery columns are null until MainActivity has read the account's mastery.
    private sealed record DedicationRow(
        Guid AccountId,
        int ChampionId,
        double PlayRate,
        int ChampionMatches,
        int TotalMatches,
        bool IsOtp,
        long? MasteryPoints,
        int? MasteryRank,
        DateTime? MasteryLastPlayUtc);
}
