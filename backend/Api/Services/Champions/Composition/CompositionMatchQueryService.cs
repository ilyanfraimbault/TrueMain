using Core.Lol.Patches;
using Core.Lol.Ranking;
using Core.Options;
using Data;
using Data.Aggregation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Matchups;
using TrueMain.Services.Champions.Scopes;
using TrueMain.Services.Sql;

namespace TrueMain.Services.Champions.Composition;

/// <summary>
/// Finds the historical games most similar to a requested (possibly partial) draft for a
/// champion at a position: the selection stage of the composition-based build recommender. The
/// hard filter is champion, position and the role opponent when pinned; the rest of the
/// composition ranks, it never filters.
/// </summary>
public interface ICompositionMatchQueryService
{
    Task<CompositionMatchesResult> FindTopMatchesAsync(
        CompositionSearchCriteria criteria,
        CancellationToken ct);
}

/// <summary>
/// Live composition match search over the full participant pool, harvested rows included: a
/// build is valid whether or not its player is tracked. Only the match side is the cohort's
/// (<see cref="ChampionCohort.Games"/>), so a remake never votes.
/// </summary>
/// <remarks>
/// <para>
/// SQL narrows to the candidates and joins their nine co-participants as slim rows; scoring then
/// runs in memory on the pure <see cref="CompositionSimilarityScorer"/>, so the weights stay
/// unit-testable.
/// </para>
/// <para>
/// The role opponent is filtered in the database (<see cref="MatchupParticipantQuery"/>, shared
/// with <see cref="ChampionMatchupBuildsQueryService"/>): filtering in memory meant loading the
/// champion's whole retained history to keep one matchup.
/// The pool is then the matchup itself, small enough that the selection keeps every game of it
/// rather than a top-K.
/// </para>
/// </remarks>
public sealed class CompositionMatchQueryService(
    TrueMainDbContext db,
    IOptions<MainAnalysisOptions> analysisOptions,
    IOptions<CompositionSearchOptions> searchOptions)
    : ICompositionMatchQueryService
{
    public async Task<CompositionMatchesResult> FindTopMatchesAsync(
        CompositionSearchCriteria criteria,
        CancellationToken ct)
    {
        var options = searchOptions.Value;
        var weights = new CompositionScoreWeights(
            options.RoleOpponentWeight, options.EnemyWeight, options.AllyWeight);

        // Same queue as the sibling champion reads, and the same LIKE prefix bridge from the patch input
        // to the stored GameVersion.
        var queueId = (int)analysisOptions.Value.QueueId;
        var normalizedPatch = PatchFilter.Normalize(criteria.Patch);

        var bands = EloBracket.ResolveFilterOrEmpty(criteria.EloBracket);

        // A build only transfers between games of the same matchup, so a candidate without the pinned
        // opponent is excluded rather than out-scored, in SQL.
        var matchupRequested = criteria.Enemies.TryGetValue(criteria.Position, out var roleOpponentId);

        var candidates = LiveCandidates(criteria, matchupRequested, roleOpponentId, queueId, normalizedPatch, bands);

        // Newest first, bounded by the guardrail; patches are chronological, so recency already fills
        // from the current patch first.
        var cappedCandidates = candidates
            .OrderByDescending(x => x.GameStartTimeUtc)
            .ThenBy(x => x.MatchId)
            .Take(options.CandidatePoolCap);

        // One round trip: the capped candidates joined to their nine co-participants.
        var rows = await cappedCandidates
            .SelectMany(
                c => db.MatchParticipants.Where(o =>
                    o.MatchId == c.MatchId && o.ParticipantId != c.ParticipantId),
                (c, o) => new
                {
                    c.MatchId,
                    c.ParticipantId,
                    c.TeamId,
                    c.Win,
                    c.Puuid,
                    c.GameStartTimeUtc,
                    c.GameVersion,
                    OtherTeamId = o.TeamId,
                    OtherPosition = o.TeamPosition,
                    OtherChampionId = o.ChampionId,
                })
            .ToListAsync(ct);

        // The champion's mains (bounded, served by the partial IsMain index), so the selection can
        // prefer games piloted by a main.
        var mainPuuids = await LoadMainPuuidsAsync(criteria.ChampionId, ct);

        var maxScore = CompositionSimilarityScorer.MaxScore(criteria, weights);
        var liveCandidates = rows.Select(r => (r.MatchId, r.ParticipantId)).Distinct().Count();

        // Past the full-match window the pool continues in the truncated seats, under the same cap,
        // newest first: a match is live or truncated, never both. A player's own games stay live ones,
        // since a truncated seat keeps no puuid.
        var truncated = criteria.Puuid is not null || liveCandidates >= options.CandidatePoolCap
            ? []
            : await LoadTruncatedAsync(
                criteria, weights, matchupRequested, roleOpponentId, queueId, normalizedPatch, bands,
                options.CandidatePoolCap - liveCandidates, ct);

        // The patch every vote is weighed against: the one asked for, or the newest the pool holds,
        // read off the rows in hand; asking the database would order the champion's whole history. Only
        // the relative weight matters.
        var currentPatch = normalizedPatch
            ?? NewestPatch(rows.Select(r => r.GameVersion).Concat(truncated.Select(seat => seat.Patch)));

        var scored = rows
            .GroupBy(r => (r.MatchId, r.ParticipantId))
            .Select(g =>
            {
                var first = g.First();
                var slots = g
                    .Select(r => new CompositionSlot(
                        r.OtherTeamId != first.TeamId, r.OtherPosition, r.OtherChampionId))
                    .ToList();
                var score = CompositionSimilarityScorer.Score(criteria, weights, slots);
                var isTruemain = mainPuuids.Contains(first.Puuid);
                return new CompositionMatchRef
                {
                    MatchId = g.Key.MatchId,
                    ParticipantId = g.Key.ParticipantId,
                    Score = score,
                    Win = first.Win,
                    GameStartTimeUtc = first.GameStartTimeUtc,
                    Puuid = first.Puuid,
                    IsTruemain = isTruemain,
                    IsCurrentPatch = currentPatch is not null
                        && PatchVersion.Normalize(first.GameVersion) == currentPatch,
                };
            })
            .ToList();

        // Games piloted by a main first, then similarity, then recency. The provenance drawer pages this
        // order, so it stays deterministic whether or not the selection is truncated.
        scored.AddRange(truncated.Select(seat => seat.ToMatchRef(currentPatch)));

        var ranked = scored
            .OrderByDescending(m => m.IsTruemain)
            .ThenByDescending(m => m.Score)
            .ThenByDescending(m => m.GameStartTimeUtc)
            .ThenBy(m => m.MatchId, StringComparer.Ordinal);

        // With the matchup filtered in SQL, every game of the pool counts, weighted by patch and pilot.
        // Without a pinned opponent the pool is the champion's recent games, where similarity stops
        // deciding past the top and hydrating the rest would cost more than it informs: top-K applies.
        var selected = matchupRequested
            ? ranked.ToList()
            : ranked.Take(options.TopK).ToList();

        return BuildResult(criteria, normalizedPatch, scored.Count, selected, maxScore, matchupRequested);
    }

    /// <summary>The live seats of the champion at the position, on the request's filters, joined to their match.</summary>
    private IQueryable<MatchupParticipantRow> LiveCandidates(
        CompositionSearchCriteria criteria,
        bool matchupRequested,
        int roleOpponentId,
        int queueId,
        string? normalizedPatch,
        IReadOnlyList<string>? bands)
    {
        var participants = db.MatchParticipants
            .AsNoTracking()
            .Where(p => p.ChampionId == criteria.ChampionId && p.TeamPosition == criteria.Position);
        if (bands is not null)
        {
            participants = participants.Where(p => bands.Contains(p.EloBracket));
        }

        // One player's games only: their draft build, the matchup rules unchanged.
        if (criteria.Puuid is { } puuid)
        {
            participants = participants.Where(p => p.Puuid == puuid);
        }

        return matchupRequested
            ? MatchupParticipantQuery.Facing(
                db, participants, roleOpponentId, criteria.Position, queueId, normalizedPatch)
            : participants.Join(
                ChampionCohort.Games(db, queueId, normalizedPatch),
                p => p.MatchId,
                m => m.Id,
                (p, m) => new MatchupParticipantRow
                {
                    MatchId = p.MatchId,
                    ParticipantId = p.ParticipantId,
                    TeamId = p.TeamId,
                    Win = p.Win,
                    Puuid = p.Puuid,
                    GameStartTimeUtc = m.GameStartTimeUtc,
                    GameVersion = m.GameVersion,
                });
    }

    private async Task<HashSet<string>> LoadMainPuuidsAsync(int championId, CancellationToken ct)
        => (await db.MainChampionStats
                .AsNoTracking()
                .Where(s => s.ChampionId == championId && s.IsMain && s.IsActive)
                .Select(s => s.Puuid)
                .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

    private static CompositionMatchesResult BuildResult(
        CompositionSearchCriteria criteria,
        string? normalizedPatch,
        int candidatePoolSize,
        List<CompositionMatchRef> selected,
        int maxScore,
        bool matchupRequested)
    {
        return new CompositionMatchesResult
        {
            ChampionId = criteria.ChampionId,
            Position = criteria.Position,
            Patch = normalizedPatch,
            CandidatePoolSize = candidatePoolSize,
            TruemainGameCount = selected.Count(m => m.IsTruemain),
            MaxPossibleScore = maxScore,
            MeanSimilarity = maxScore == 0 || selected.Count == 0
                ? 0d
                : selected.Average(m => (double)m.Score / maxScore),
            MatchupRequested = matchupRequested,
            MatchupFound = !matchupRequested || selected.Count > 0,
            Matches = selected,
        };
    }

    /// <summary>A truncated seat of the pool, scored against the draft from its match's other seats.</summary>
    private sealed record TruncatedCandidate(
        string MatchId,
        int ParticipantId,
        int Score,
        bool Win,
        DateTime GameStartTimeUtc,
        string Patch,
        bool IsTruemain)
    {
        public CompositionMatchRef ToMatchRef(string? currentPatch) => new()
        {
            MatchId = MatchId,
            ParticipantId = ParticipantId,
            Score = Score,
            Win = Win,
            GameStartTimeUtc = GameStartTimeUtc,
            Puuid = string.Empty,
            IsTruemain = IsTruemain,
            IsCurrentPatch = currentPatch is not null && Patch == currentPatch,
            IsTruncated = true,
        };
    }

    /// <summary>
    /// The newest truncated seats of the champion at the position, on the live pool's filters, each
    /// scored like a live game. A truncated match keeps only its tracked seats, so its draft reads as
    /// partly unknown and scores accordingly.
    /// </summary>
    private async Task<List<TruncatedCandidate>> LoadTruncatedAsync(
        CompositionSearchCriteria criteria,
        CompositionScoreWeights weights,
        bool matchupRequested,
        int roleOpponentId,
        int queueId,
        string? patch,
        IReadOnlyList<string>? bands,
        int limit,
        CancellationToken ct)
    {
        var candidates = matchupRequested
            ? TruncatedMatchupQuery.Facing(db, criteria.ChampionId, roleOpponentId, criteria.Position, queueId, patch, bands)
            : TruncatedMatchupQuery.Seats(db, criteria.ChampionId, criteria.Position, queueId, patch, bands);

        var seats = await candidates
            .OrderByDescending(seat => seat.GameStartTimeUtc)
            .ThenBy(seat => seat.MatchId)
            .Take(limit)
            .Select(seat => new { seat.MatchId, seat.ParticipantId, seat.TeamId, seat.Win, seat.GameStartTimeUtc, seat.Patch, seat.RiotAccountId })
            .ToListAsync(ct);
        if (seats.Count == 0)
        {
            return [];
        }

        var matchIds = seats.Select(seat => seat.MatchId).Distinct().ToList();
        var others = (await db.TruncatedMatchSeats
                .AsNoTracking()
                .Where(other => matchIds.Contains(other.MatchId))
                .Select(other => new { other.MatchId, other.ParticipantId, other.TeamId, other.TeamPosition, other.ChampionId })
                .ToListAsync(ct))
            .ToLookup(other => other.MatchId, StringComparer.Ordinal);

        var accountIds = seats.Where(seat => seat.RiotAccountId != null).Select(seat => seat.RiotAccountId!.Value).Distinct().ToList();
        var mainAccounts = (await db.RiotAccounts
                .AsNoTracking()
                .Where(account => accountIds.Contains(account.Id))
                .Join(
                    db.MainChampionStats.AsNoTracking().Where(stat => stat.ChampionId == criteria.ChampionId && stat.IsMain && stat.IsActive),
                    account => new { account.PlatformId, account.Puuid },
                    stat => new { stat.PlatformId, stat.Puuid },
                    (account, _) => account.Id)
                .ToListAsync(ct))
            .ToHashSet();

        return [.. seats.Select(seat => new TruncatedCandidate(
            seat.MatchId,
            seat.ParticipantId,
            CompositionSimilarityScorer.Score(
                criteria,
                weights,
                [.. others[seat.MatchId]
                    .Where(other => other.ParticipantId != seat.ParticipantId)
                    .Select(other => new CompositionSlot(other.TeamId != seat.TeamId, other.TeamPosition, other.ChampionId))]),
            seat.Win,
            seat.GameStartTimeUtc,
            seat.Patch,
            seat.RiotAccountId is { } accountId && mainAccounts.Contains(accountId)))];
    }

    /// <summary>
    /// Highest <c>major.minor</c> among the game versions, or null when none parses. Compared as
    /// versions: as strings <c>16.9</c> sorts after <c>16.10</c>.
    /// </summary>
    private static string? NewestPatch(IEnumerable<string> gameVersions)
    {
        PatchVersion? newest = null;
        foreach (var gameVersion in gameVersions)
        {
            if (PatchVersion.TryParse(gameVersion, out var parsed)
                && (newest is null || parsed > newest.Value))
            {
                newest = parsed;
            }
        }

        return newest?.ToMajorMinor();
    }
}
