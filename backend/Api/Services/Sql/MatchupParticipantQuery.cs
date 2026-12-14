using Data;
using Data.Aggregation;
using Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace TrueMain.Services.Sql;

/// <summary>
/// One participant that faced a given lane opponent, with the columns both matchup readers project.
/// </summary>
/// <remarks>
/// Object-initializer syntax, not a positional record: Npgsql's EF provider cannot translate a
/// later <c>OrderBy</c>/<c>Select</c> over a positional constructor re-embedded from a
/// <c>Join</c>'s result selector.
/// </remarks>
public sealed record MatchupParticipantRow
{
    public required string MatchId { get; init; }

    public required int ParticipantId { get; init; }

    public required int TeamId { get; init; }

    public required bool Win { get; init; }

    public required string Puuid { get; init; }

    public required DateTime GameStartTimeUtc { get; init; }

    public required string GameVersion { get; init; }
}

/// <summary>
/// What "faced champion X in lane" means, spelled as SQL once, for the matchup-scoped champion
/// page and the composition recommender, so the two definitions cannot drift.
/// </summary>
public static class MatchupParticipantQuery
{
    /// <summary>
    /// Narrows <paramref name="participants"/> to those whose match also holds
    /// <paramref name="opponentChampionId"/> at <paramref name="position"/> on the other team, in a game
    /// (not a remake) of <paramref name="queueId"/> and, when given, on <paramref name="patch"/>.
    /// </summary>
    /// <param name="db">Context the opponent and match sides are read from.</param>
    /// <param name="participants">
    /// The already-narrowed player side; each reader scopes it differently.
    /// </param>
    /// <param name="opponentChampionId">Champion that must be standing in the other lane.</param>
    /// <param name="position">Canonical Riot position; both sides are matched on it.</param>
    /// <param name="queueId">Queue the match must belong to.</param>
    /// <param name="patch">Optional <c>major.minor</c> patch; null spans the retained window.</param>
    public static IQueryable<MatchupParticipantRow> Facing(
        TrueMainDbContext db,
        IQueryable<MatchParticipant> participants,
        int opponentChampionId,
        string position,
        int queueId,
        string? patch)
    {
        return participants
            .Join(
                db.MatchParticipants.AsNoTracking().Where(o =>
                    o.ChampionId == opponentChampionId && o.TeamPosition == position),
                p => p.MatchId,
                o => o.MatchId,
                (p, o) => new { Participant = p, Opponent = o })
            .Where(pair => pair.Opponent.TeamId != pair.Participant.TeamId)
            .Join(
                // Games, not remakes: a pre-5-minute vote carries no build and no matchup.
                ChampionCohort.Games(db, queueId, patch),
                pair => pair.Participant.MatchId,
                m => m.Id,
                (pair, m) => new MatchupParticipantRow
                {
                    MatchId = pair.Participant.MatchId,
                    ParticipantId = pair.Participant.ParticipantId,
                    TeamId = pair.Participant.TeamId,
                    Win = pair.Participant.Win,
                    Puuid = pair.Participant.Puuid,
                    GameStartTimeUtc = m.GameStartTimeUtc,
                    GameVersion = m.GameVersion,
                });
    }
}
