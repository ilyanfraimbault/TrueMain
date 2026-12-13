using Core.Lol.Performance;
using Core.Options;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Truemains;
using TrueMain.Services.Champions.Scopes;
using TrueMain.Services.Truemains.Identity;

namespace TrueMain.Services.Truemains.PlayerChampions;

/// <summary>
/// Aggregates the per-match performance score over one player's recent ranked games on one
/// champion, for the player-scoped champion page.
/// </summary>
/// <remarks>
/// <para>
/// A form metric, not a career one: only the last <see cref="Window"/> games are graded, which
/// also keeps the read cheap, since each graded match needs its ten participants, timeline marks
/// and kill positions.
/// </para>
/// <para>
/// Below <see cref="ChampionsListOptions.MinPlayerBuildGames"/> graded games every average is
/// suppressed rather than published with a caveat, and each component reports the games it was
/// available in, so a game with no timeline is left out of the laning average instead of dragging
/// it toward zero.
/// </para>
/// </remarks>
public sealed class PlayerChampionPerformanceQueryService(
    TrueMainDbContext db,
    TruemainAccountResolver resolver,
    IOptions<MainAnalysisOptions> options,
    IOptions<ChampionsListOptions> championsOptions,
    IMemoryCache cache)
{
    /// <summary>
    /// Most recent ranked games on the champion the panel grades: about one page of match history, so
    /// a reader can line the average up against its games.
    /// </summary>
    public const int Window = 20;

    /// <summary>
    /// Graded games below which the averages are suppressed: the floor the player's builds read
    /// uses, so the page never calls a sample enough to name a build but too few to grade.
    /// </summary>
    private int MinGames => championsOptions.Value.MinPlayerBuildGames;

    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The performance aggregate. Null only when the name tag is malformed or the account unknown; a
    /// known player with no games on the champion is a 200 with zero counts.
    /// </summary>
    /// <param name="nameTag">The player's Riot id in <c>Name-TAG</c> route form.</param>
    /// <param name="scope">
    /// The champion, its lane (every lane when none) and its patch (every patch when null).
    /// </param>
    /// <param name="ct">Request cancellation token.</param>
    public async Task<PlayerChampionPerformanceResponse?> GetAsync(
        string nameTag,
        ChampionScope scope,
        CancellationToken ct)
    {
        var championId = scope.ChampionId;
        if (championId <= 0)
        {
            return null;
        }

        var normalizedPatch = scope.Patch;
        var normalizedPosition = scope.Lane;

        var account = await resolver.ResolveAsync(nameTag, ct);
        if (account is null)
        {
            return null;
        }

        var cacheKey = $"truemains:champion-performance:{account.Id}:{championId}"
                       + $":{normalizedPatch ?? "all"}:{normalizedPosition ?? "all"}";
        return await cache.GetOrComputeAsync(
            cacheKey,
            CacheTtl,
            token => ComputeAsync(account, championId, normalizedPatch, normalizedPosition, token),
            ct);
    }

    private async Task<PlayerChampionPerformanceResponse> ComputeAsync(
        TruemainAccountRef account,
        int championId,
        string? normalizedPatch,
        string? normalizedPosition,
        CancellationToken ct)
    {
        var queueId = (int)options.Value.QueueId;
        // Only the match ids of the window: every stat is re-read below with the other nine participants,
        // so the score comes from the rows the detail page uses. The match id makes the order total, or
        // two games of the same second could swap across the window edge between identical requests.
        var windowMatchIds = await (
            from p in db.MatchParticipants.AsNoTracking()
            join m in db.Matches.AsNoTracking() on p.MatchId equals m.Id
            where p.Puuid == account.Puuid
                  && p.ChampionId == championId
                  && m.QueueId == queueId
                  && (normalizedPatch == null || m.Patch == normalizedPatch)
                  && (normalizedPosition == null || p.TeamPosition == normalizedPosition)
            orderby m.GameStartTimeUtc descending, m.Id descending
            select new { p.MatchId, m.GameDurationSeconds })
            .Take(Window)
            .ToListAsync(ct);

        if (windowMatchIds.Count == 0)
        {
            return Empty(championId, normalizedPosition, normalizedPatch);
        }

        var matchIds = windowMatchIds.Select(m => m.MatchId).ToList();
        var durationByMatch = windowMatchIds
            .GroupBy(m => m.MatchId)
            .ToDictionary(g => g.Key, g => g.First().GameDurationSeconds);

        // Projections stay scalar and are shaped into structs in memory, so nothing depends on EF
        // translating a record-struct constructor.
        var participantRows = await db.MatchParticipants
            .AsNoTracking()
            .Where(p => matchIds.Contains(p.MatchId))
            .Select(p => new
            {
                p.MatchId,
                p.Puuid,
                p.ParticipantId,
                p.TeamId,
                p.TeamPosition,
                p.Win,
                p.Kills,
                p.Deaths,
                p.Assists,
                Cs = p.TotalMinionsKilled + p.NeutralMinionsKilled,
                p.TotalDamageDealtToChampions,
                p.GoldEarned,
                p.VisionScore,
            })
            .ToListAsync(ct);

        var participants = participantRows
            .Select(p => new
            {
                p.MatchId,
                p.Puuid,
                Participant = new ScoredParticipant(
                    p.ParticipantId,
                    p.TeamId,
                    p.TeamPosition,
                    p.Win,
                    p.Kills,
                    p.Deaths,
                    p.Assists,
                    p.Cs,
                    p.TotalDamageDealtToChampions,
                    p.GoldEarned,
                    p.VisionScore),
            })
            .ToList();

        var marks = await db.MatchParticipantTimelineSnapshots
            .AsNoTracking()
            .Where(s => matchIds.Contains(s.MatchId))
            .Select(s => new
            {
                s.MatchId,
                s.ParticipantId,
                s.IntervalMinute,
                Cs = s.MinionsKilled + s.JungleMinionsKilled,
                s.TotalGold,
                s.Xp,
            })
            .ToListAsync(ct);

        var marksByMatch = marks
            .GroupBy(r => r.MatchId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyDictionary<(int ParticipantId, int Minute), TimelineMark>)g
                    .GroupBy(r => (r.ParticipantId, Minute: r.IntervalMinute))
                    .ToDictionary(
                        inner => inner.Key,
                        inner =>
                        {
                            var row = inner.First();
                            return new TimelineMark(
                                row.ParticipantId, row.IntervalMinute, row.Cs, row.TotalGold, row.Xp);
                        }));

        var accumulator = new ScoreAccumulator(MinGames);

        foreach (var group in participants.GroupBy(p => p.MatchId))
        {
            var roster = group.Select(p => p.Participant).ToList();
            var self = group.FirstOrDefault(p => p.Puuid == account.Puuid);
            if (self is null)
            {
                // The window came from this player's rows, so a missing self row means the set changed mid-read.
                continue;
            }

            var built = PerformanceInputs.BuildMatchInputs(
                roster,
                durationByMatch.GetValueOrDefault(group.Key),
                marksByMatch.TryGetValue(group.Key, out var mm) ? mm : PerformanceInputs.NoMarks);

            var placements = MatchScoring.Rank(built);
            var selfInput = built.First(b => b.Participant.ParticipantId == self.Participant.ParticipantId).Input;
            var selfPlacement = placements[self.Participant.ParticipantId];

            accumulator.Add(
                PerformanceScore.Explain(selfInput),
                topOfTeam: selfPlacement.IsMvp || selfPlacement.IsAce);
        }

        return accumulator.ToResponse(championId, normalizedPosition, normalizedPatch);
    }

    private PlayerChampionPerformanceResponse Empty(int championId, string? position, string? patch)
        => new()
        {
            ChampionId = championId,
            Position = position,
            Patch = patch,
            Games = 0,
            MinGames = MinGames,
            Window = Window,
        };

    /// <summary>
    /// Running totals over the window. Each component keeps its own denominator, so a dropped
    /// component lowers its sample rather than its average.
    /// </summary>
    private sealed class ScoreAccumulator(int minGames)
    {
        private static readonly PerformanceComponentKind[] Kinds = Enum.GetValues<PerformanceComponentKind>();

        private readonly double[] _componentTotals = new double[Kinds.Length];
        private readonly int[] _componentGames = new int[Kinds.Length];
        private readonly double[] _weightTotals = new double[Kinds.Length];

        private int _games;
        private int _scoreTotal;
        private int _best;
        private int _worst = int.MaxValue;
        private int _topOfTeam;

        public void Add(PerformanceScoreBreakdown breakdown, bool topOfTeam)
        {
            _games++;
            _scoreTotal += breakdown.Score;
            _best = Math.Max(_best, breakdown.Score);
            _worst = Math.Min(_worst, breakdown.Score);
            if (topOfTeam)
            {
                _topOfTeam++;
            }

            for (var i = 0; i < Kinds.Length; i++)
            {
                var component = breakdown.Components[i];

                // The nominal weight belongs to the role, so it averages over every game, including one where the
                // component was dropped; only the grade needs the narrower denominator.
                _weightTotals[i] += component.Weight;
                if (component.Value is { } value)
                {
                    _componentTotals[i] += value;
                    _componentGames[i]++;
                }
            }
        }

        public PlayerChampionPerformanceResponse ToResponse(int championId, string? position, string? patch)
        {
            if (_games < minGames)
            {
                return new PlayerChampionPerformanceResponse
                {
                    ChampionId = championId,
                    Position = position,
                    Patch = patch,
                    Games = _games,
                    MinGames = minGames,
                    Window = Window,
                };
            }

            var components = new PlayerChampionPerformanceComponent[Kinds.Length];
            for (var i = 0; i < Kinds.Length; i++)
            {
                components[i] = new PlayerChampionPerformanceComponent
                {
                    Kind = Kinds[i],
                    Weight = _weightTotals[i] / _games,
                    Value = _componentGames[i] == 0
                        ? null
                        : _componentTotals[i] / _componentGames[i],
                    Games = _componentGames[i],
                };
            }

            return new PlayerChampionPerformanceResponse
            {
                ChampionId = championId,
                Position = position,
                Patch = patch,
                Games = _games,
                MinGames = minGames,
                Window = Window,
                AverageScore = (double)_scoreTotal / _games,
                BestScore = _best,
                WorstScore = _worst,
                TopOfTeamRate = (double)_topOfTeam / _games,
                Components = components,
            };
        }
    }
}
