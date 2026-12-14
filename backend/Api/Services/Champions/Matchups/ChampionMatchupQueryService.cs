using Core.Lol.Ranking;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Matchups;

/// <summary>
/// Champion lane matchups. Every global slice, the leaderboard and the single-opponent search
/// alike, is read from <c>champion_matchup_stats</c> and folded to the patch and elo scope. One
/// player's own matchups are a separate, live read (<c>PlayerChampionMatchupQueryService</c>),
/// since the aggregate has no account dimension.
/// </summary>
/// <remarks>
/// <para>
/// The search and the leaderboard read the same rows: a live join sees only the retention window
/// while the aggregate keeps every patch it folded, so the two would disagree on the same
/// matchup.
/// </para>
/// <para>
/// The leaderboard drops anything under <c>max(MinMatchupGames, MinMatchupPlayRate × total)</c>
/// (see <see cref="ChampionsListOptions.MinMatchupPlayRate"/>); the search, a deliberate lookup,
/// answers with whatever games exist.
/// </para>
/// </remarks>
public sealed class ChampionMatchupQueryService(
    TrueMainDbContext db,
    IOptions<ChampionsListOptions> championsOptions,
    IChampionReadCache cache)
{
    /// <summary>
    /// Lists a champion's lane matchups at a position: for every opponent sharing its lane in the
    /// same match, the head-to-head games and wins, the lane counters behind them and the Wilson
    /// bounds a caller ranks on.
    /// </summary>
    /// <param name="scope">
    /// The champion side: its lane (required), its patch (null spans every patch with data) and its
    /// elo filter, an exact tier or a cumulative "X+" threshold (null spans every band).
    /// </param>
    /// <param name="opponentChampionId">
    /// Optional opponent. When set, only that head-to-head is returned (one entry or none) and every
    /// floor is dropped: a deliberate lookup answers with what exists, from one game up.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The matchups by win rate descending, floored by
    /// <see cref="TrueMain.Options.ChampionsListOptions.MinMatchupGames"/> and
    /// <see cref="TrueMain.Options.ChampionsListOptions.MinMatchupPlayRate"/>; empty, never 404, when
    /// none clears. Callers slice best and worst on
    /// <see cref="ChampionMatchupEntry.WinRateLowerBound"/> and
    /// <see cref="ChampionMatchupEntry.WinRateUpperBound"/>, not on this order.
    /// </returns>
    public Task<ChampionMatchupsResponse> GetAsync(
        ChampionScope scope,
        int? opponentChampionId,
        CancellationToken ct)
        => cache.GetOrComputeAsync(
            $"champions:matchups:{scope.CacheToken()}:{opponentChampionId?.ToString() ?? "any"}",
            token => ComputeAsync(scope, opponentChampionId, token),
            ct);

    private async Task<ChampionMatchupsResponse> ComputeAsync(
        ChampionScope scope,
        int? opponentChampionId,
        CancellationToken ct)
    {
        var position = scope.RequiredPosition;
        var normalizedPatch = scope.Patch;

        var bands = EloBracket.ResolveFilterOrEmpty(scope.EloBracket);

        var matchups = await ReadFromAggregateAsync(
            scope.ChampionId, position, normalizedPatch, opponentChampionId, bands, ct);

        return new ChampionMatchupsResponse
        {
            ChampionId = scope.ChampionId,
            Position = position,
            Patch = normalizedPatch,
            Matchups = matchups,
        };
    }

    private async Task<List<ChampionMatchupEntry>> ReadFromAggregateAsync(
        int championId,
        string position,
        string? normalizedPatch,
        int? opponentChampionId,
        IReadOnlyCollection<string>? bands,
        CancellationToken ct)
    {
        // Stored rows carry no floor: fold to the scope first, so the all-patches view floors on the
        // real total rather than on one slice.
        var query = db.ChampionMatchupStats
            .AsNoTracking()
            .Where(s => s.ChampionId == championId && s.TeamPosition == position);
        if (normalizedPatch is not null)
        {
            query = query.Where(s => s.Patch == normalizedPatch);
        }
        if (bands is not null)
        {
            query = query.Where(s => bands.Contains(s.EloBracket));
        }

        // The search narrows to its opponent in SQL, an indexed seek, never materialising the field.
        var scopedQuery = opponentChampionId is { } opponent
            ? query.Where(s => s.OpponentChampionId == opponent)
            : query;

        var rows = await scopedQuery
            .GroupBy(s => s.OpponentChampionId)
            .Select(g => new
            {
                Opponent = g.Key,
                Games = g.Sum(x => x.Games),
                Wins = g.Sum(x => x.Wins),
                // Summed over the same scope as games and wins, so the lane figure describes the same slice.
                LaneWins = g.Sum(x => x.LaneWins),
                LaneLosses = g.Sum(x => x.LaneLosses),
                // The gap carries its own denominator: rows folded before it existed contribute outcomes but no
                // gap, and summing both keeps the average over exactly what was measured.
                GoldDiffSum = g.Sum(x => x.LaneGoldDiffSum),
                GoldDiffGames = g.Sum(x => x.LaneGoldDiffGames),
                // Own denominator, for the same reason as the gold gap.
                XpDiffSum = g.Sum(x => x.LaneXpDiffSum),
                XpDiffGames = g.Sum(x => x.LaneXpDiffGames),
            })
            // The lane fold can insert a zero-game row when it reaches a matchup before its sibling; nobody
            // played it, and it would divide by zero.
            .Where(x => x.Games > 0)
            .ToListAsync(ct);

        // The champion's whole opponent field before any floor: the denominator of the play-rate floor
        // and of how often a matchup happens. The search reads one row and cannot sum its way there, so
        // it takes a second indexed SUM over the same scope.
        var totalGames = opponentChampionId is null
            ? rows.Sum(x => (long)x.Games)
            : await query.SumAsync(s => (long)s.Games, ct);

        var qualifying = opponentChampionId is null
            ? rows.Where(x => x.Games >= LeaderboardFloor(totalGames))
            : rows;

        return MatchupEntries.ToOrdered(
            qualifying.Select(x => new MatchupRow(
                x.Opponent,
                x.Games,
                x.Wins,
                totalGames,
                new LaneOutcome(x.LaneWins, x.LaneLosses, x.GoldDiffSum, x.GoldDiffGames, x.XpDiffSum, x.XpDiffGames))),
            championsOptions.Value.MinDecidedLaneGames);
    }

    /// <summary>
    /// Games a matchup needs to make the leaderboard: the larger of the absolute floor and the
    /// champion's volume times the play-rate floor.
    /// </summary>
    /// <remarks>
    /// The absolute floor matters on a champion nobody plays, where a share is a fraction of a game;
    /// the share matters on a popular one, where a handful of games is noise that outranks the real
    /// matchups. Rounded up, so the share floor is never softened.
    /// </remarks>
    private int LeaderboardFloor(long totalGames)
    {
        var settings = championsOptions.Value;
        var shareFloor = settings.MinMatchupPlayRate <= 0d
            ? 0
            : (int)Math.Ceiling(settings.MinMatchupPlayRate * totalGames);

        return Math.Max(settings.MinMatchupGames, shareFloor);
    }
}
