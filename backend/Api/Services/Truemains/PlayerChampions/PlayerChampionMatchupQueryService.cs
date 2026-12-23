using Core.Lol.Map;
using Core.Options;
using Data;
using Data.Aggregation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Matchups;
using TrueMain.Services.Champions.Scopes;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Services.Truemains.PlayerChampions;

/// <summary>
/// One player's lane matchups on a champion, in the global endpoint's
/// <see cref="ChampionMatchupsResponse"/>. Computed live by self-joining
/// <c>match_participants</c> to the lane opponent: the matchup aggregate has no account dimension.
/// </summary>
public sealed class PlayerChampionMatchupQueryService(
    TruemainAccountResolver resolver,
    TrueMainDbContext db,
    IOptions<MainAnalysisOptions> options,
    IChampionReadCache cache)
{
    /// <summary>
    /// The player's lane matchups in <paramref name="scope"/>: its lane, or
    /// <see cref="LanePositions.AllPositions"/>, where each game pairs with the opponent of the
    /// position the player held. Every opponent faced is listed, unfloored. <see langword="null"/>
    /// when the name tag is malformed or no account matches (404). <paramref name="opponentChampionId"/>
    /// narrows to one head-to-head.
    /// </summary>
    public async Task<ChampionMatchupsResponse?> GetAsync(
        string nameTag,
        ChampionScope scope,
        int? opponentChampionId,
        CancellationToken ct)
    {
        var account = await resolver.ResolveAsync(nameTag, ct);
        if (account is null)
        {
            return null;
        }

        var position = scope.RequiredPosition;
        var normalizedPatch = scope.Patch;

        var matchups = await cache.GetOrComputeAsync(
            $"champions:matchups:player:{account.Id}:{scope.CacheToken()}:{opponentChampionId?.ToString() ?? "any"}",
            token => ComputeAsync(scope.ChampionId, position, normalizedPatch, account.Id, opponentChampionId, token),
            ct);

        return new ChampionMatchupsResponse
        {
            ChampionId = scope.ChampionId,
            Position = position,
            Patch = normalizedPatch,
            Matchups = matchups,
        };
    }

    // A rank filter is meaningless on one player's own games: the route takes none and the join reads
    // every band.
    private async Task<List<ChampionMatchupEntry>> ComputeAsync(
        int championId,
        string position,
        string? normalizedPatch,
        Guid riotAccountId,
        int? opponentChampionId,
        CancellationToken ct)
    {
        // Same queue as the sibling champion reads, so the slice matches the build and summary pages.
        var queueId = (int)options.Value.QueueId;

        // No games floor: a player meets most opponents once or twice, so any floor empties the list, and
        // a reader wants their own history against a pick however thin. The row carries its game count.

        // The champion side: this champion at this position (every lane under ALL), narrowed to the one
        // account, in the cohort's games: one player's own games, never a remake.
        var games = ChampionCohort.Games(db, queueId, normalizedPatch);
        var championRows = db.MatchParticipants
            .AsNoTracking()
            .Where(p1 => p1.ChampionId == championId)
            .Where(p1 => p1.RiotAccountId == riotAccountId)
            .Where(p1 => games.Any(m => m.Id == p1.MatchId));
        championRows = string.Equals(position, LanePositions.AllPositions, StringComparison.Ordinal)
            // Only a real lane position pairs with a role opponent: an unassigned row would pair with the
            // other team's unassigned one.
            ? championRows.Where(p1 => LanePositions.All.Contains(p1.TeamPosition))
            : championRows.Where(p1 => p1.TeamPosition == position);

        // Same match, same position, opposite team. Kept whole, unnarrowed and unfloored, because it is
        // also the player's opponent field the play rate is a share of.
        var opponentPairs = championRows
            .SelectMany(
                p1 => db.MatchParticipants.Where(p2 =>
                    p2.MatchId == p1.MatchId
                    && p2.TeamPosition == p1.TeamPosition
                    && p2.TeamId != p1.TeamId),
                (p1, p2) => new
                {
                    p1.MatchId,
                    SelfParticipantId = p1.ParticipantId,
                    OpponentParticipantId = p2.ParticipantId,
                    Opponent = p2.ChampionId,
                    p1.Win,
                });

        // The player's whole field, counted rather than summed from the rows below, which are narrowed to
        // one opponent on a search and would divide a row by itself. One indexed COUNT.
        var totalGames = await opponentPairs.LongCountAsync(ct);

        // Narrowed to the requested opponent and grouped in memory: one player on one champion is a few
        // hundred rows at most, and the lane half needs each game's participant pair, which a SQL GROUP BY
        // would fold away.
        var pairs = await opponentPairs
            .Where(x => opponentChampionId == null || x.Opponent == opponentChampionId)
            .ToListAsync(ct);

        // From the player's own 15-minute snapshots, never the aggregate's counters, which are folded over
        // every tracked account and would report the population's lane as theirs.
        var lanes = await PlayerLaneOutcomes.TallyAsync(
            db,
            pairs.Select(x => new PlayerLanePair(x.MatchId, x.SelfParticipantId, x.OpponentParticipantId, x.Opponent))
                .ToList(),
            ct);

        // One line per opponent champion, across positions under ALL, and no lane floor either.
        return MatchupEntries.ToOrdered(
            pairs
                .GroupBy(x => x.Opponent)
                .Select(g => new MatchupRow(
                    g.Key,
                    g.Count(),
                    g.Count(x => x.Win),
                    totalGames,
                    lanes.TryGetValue(g.Key, out var lane)
                        ? new LaneOutcome(
                            lane.Wins, lane.Losses, lane.GoldDiffSum, lane.Measured, lane.XpDiffSum, lane.Measured)
                        : null)),
            minDecidedLanes: 1);
    }
}
