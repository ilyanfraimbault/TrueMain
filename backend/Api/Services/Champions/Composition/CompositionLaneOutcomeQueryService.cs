using Core.Lol.Lane;
using Data;
using Microsoft.EntityFrameworkCore;
using TrueMain.ReadModels.Champions;

namespace TrueMain.Services.Champions.Composition;

public interface ICompositionLaneOutcomeQueryService
{
    /// <summary>
    /// Judges the lane in the games a recommendation was computed from, the same games every other
    /// cell of the matchup tool's stat line counts.
    /// </summary>
    /// <param name="position">
    /// Canonical Riot team position both lane sides share. Already validated upstream.
    /// </param>
    /// <param name="matches">
    /// The selection's (match, participant) keys, in any order. Empty yields
    /// <see cref="CompositionLaneReadModel.Empty"/> without touching the database.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Counters over the games whose lane could be judged (both sides need a 15-minute snapshot),
    /// which is why the measured count is returned rather than assumed equal to the sample size.
    /// </returns>
    Task<CompositionLaneReadModel> GetAsync(
        string position,
        IReadOnlyList<CompositionMatchRef> matches,
        CancellationToken ct);
}

/// <summary>
/// How the lane went in the games a recommendation was computed from.
/// </summary>
/// <remarks>
/// <para>
/// Not the matchup aggregate: its champion side is mains-only while a composition sample takes
/// any pilot, so the stat line would describe two populations, and a sample with no main would
/// show no lane figure beside a non-zero games count.
/// </para>
/// <para>
/// A bounded join, not a scan: the caller hands over the keys of games it already selected (at
/// most <c>CompositionSearch:TopK</c>), so this is a primary-key lookup of two snapshot rows per
/// game.
/// </para>
/// </remarks>
public sealed class CompositionLaneOutcomeQueryService(TrueMainDbContext db)
    : ICompositionLaneOutcomeQueryService
{
    /// <summary>The mark both sides are compared at, matching the ingestor's fold.</summary>
    private const int LaneOutcomeMinute = 15;

    public async Task<CompositionLaneReadModel> GetAsync(
        string position,
        IReadOnlyList<CompositionMatchRef> matches,
        CancellationToken ct)
    {
        if (matches.Count == 0)
        {
            return CompositionLaneReadModel.Empty;
        }

        var matchIds = matches.Select(m => m.MatchId).Distinct().ToList();

        // Both sides of the lane in the selected matches, filtered to the position up front so the other
        // four lanes never cross the wire.
        var laneRows = await db.MatchParticipants
            .AsNoTracking()
            .Where(p => matchIds.Contains(p.MatchId) && p.TeamPosition == position)
            .Select(p => new { p.MatchId, p.ParticipantId, p.TeamId })
            .ToListAsync(ct);

        var readings = await db.MatchParticipantTimelineSnapshots
            .AsNoTracking()
            .Where(s => matchIds.Contains(s.MatchId) && s.IntervalMinute == LaneOutcomeMinute)
            .Select(s => new { s.MatchId, s.ParticipantId, s.TotalGold, s.Xp })
            .ToDictionaryAsync(s => (s.MatchId, s.ParticipantId), s => (s.TotalGold, s.Xp), ct);

        var byMatch = laneRows.GroupBy(r => r.MatchId).ToDictionary(g => g.Key, g => g.ToList());

        var wins = 0;
        var losses = 0;
        var measured = 0;
        long goldSum = 0;
        long xpSum = 0;

        foreach (var match in matches)
        {
            if (!byMatch.TryGetValue(match.MatchId, out var sides))
            {
                continue;
            }

            var self = sides.FirstOrDefault(r => r.ParticipantId == match.ParticipantId);
            if (self is null)
            {
                continue;
            }

            var opponent = sides.FirstOrDefault(r => r.TeamId != self.TeamId);
            if (opponent is null)
            {
                continue;
            }

            // No 15-minute reading for one side: a real game, but not a lane anyone can call. Left out of
            // every counter, as the fold does.
            if (!readings.TryGetValue((match.MatchId, self.ParticipantId), out var selfReading)
                || !readings.TryGetValue((match.MatchId, opponent.ParticipantId), out var opponentReading))
            {
                continue;
            }

            measured++;
            goldSum += selfReading.TotalGold - opponentReading.TotalGold;
            xpSum += selfReading.Xp - opponentReading.Xp;

            switch (LaneOutcomeRules.Judge(
                selfReading.TotalGold - opponentReading.TotalGold, LaneOutcomeRules.GoldLeadThreshold))
            {
                case LaneStanding.Won:
                    wins++;
                    break;
                case LaneStanding.Lost:
                    losses++;
                    break;
            }
        }

        var decided = wins + losses;

        return new CompositionLaneReadModel
        {
            MeasuredGames = measured,
            DecidedGames = decided,
            // Decided lanes only, and null rather than 0 when none were: "never settled" and "always lost"
            // must not render alike. No games floor: the cell states its denominator, and a floor would blank
            // the thin drafts the tool exists to answer.
            WinRate = decided > 0 ? (double)wins / decided : null,
            AverageGoldDiffAt15 = measured > 0 ? (double)goldSum / measured : null,
            AverageXpDiffAt15 = measured > 0 ? (double)xpSum / measured : null,
        };
    }
}
