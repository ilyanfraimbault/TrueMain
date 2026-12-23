using Core.Lol.Patches;
using Core.Lol.Ranking;
using Core.Options;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.ReadModels.Champions;

using TrueMain.RequestLogging;
using TrueMain.Services.Champions.Builds;
using TrueMain.Services.Champions.Composition;
using TrueMain.Services.Champions.Scopes;
using TrueMain.Services.Sql;

namespace TrueMain.Services.Champions.Matchups;

/// <summary>
/// The champion page scoped to one lane opponent: every build section recomputed from the games
/// where this champion faced that opponent.
/// </summary>
/// <remarks>
/// <c>champion_matchup_stats</c> has the opponent but no build data, and the pattern aggregates
/// have build data but no opponent, so a matchup-scoped build is folded live from
/// <c>match_participants</c>, the only place the two meet. Affordable because a matchup slice is
/// small; the cap is for the tail.
/// </remarks>
public sealed class ChampionMatchupBuildsQueryService(
    TrueMainDbContext db,
    ParticipantBuildFactsLoader factsLoader,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    IChampionReadCache cache,
    ILogger<ChampionMatchupBuildsQueryService> logger)
{
    /// <summary>
    /// Newest games folded for one matchup: above any real matchup's size, so an unexpectedly huge
    /// pair cannot turn a page view into an unbounded fold.
    /// </summary>
    private const int MaxMatchupGames = 2_000;

    /// <summary>
    /// Builds, variations, core and item tree recomputed from the games where the champion faced its
    /// lane opponent. A null patch resolves the newest patch the matchup was played on.
    /// </summary>
    /// <param name="matchup">The champion side, the shared lane and the opponent.</param>
    /// <param name="ct">Request cancellation token.</param>
    /// <returns>
    /// Null when no game of this matchup is retained, distinct from a response with zero builds, so
    /// the caller can say "no data for this matchup".
    /// </returns>
    public Task<ChampionResponse?> GetAsync(LaneMatchupScope matchup, CancellationToken ct)
        => cache.GetOrComputeAsync(
            $"champions:matchup-builds:{matchup.CacheToken()}",
            token => ComputeAsync(matchup, token),
            ct);

    private async Task<ChampionResponse?> ComputeAsync(LaneMatchupScope matchup, CancellationToken ct)
    {
        var championId = matchup.Champion.ChampionId;
        var opponentChampionId = matchup.OpponentChampionId;
        var position = matchup.Lane;
        if (championId <= 0 || opponentChampionId <= 0 || string.IsNullOrWhiteSpace(position))
        {
            return null;
        }

        var queueId = (int)mainAnalysisOptions.Value.QueueId;
        var requestedPatch = matchup.Champion.Patch;
        var bracketFilter = EloBracket.ResolveFilterOrEmpty(matchup.Champion.EloBracket);
        var resolvedBracket = matchup.Champion.EloBracket ?? EloBracket.All;

        // With no patch asked for, scope to the newest one this matchup was played on: the page's patch
        // selector shows one patch, so mixing two would put a number under a wrong label, and builds do
        // not survive a patch. Resolved on the same elo filter as the main query, or an elo whose games
        // sit on an older patch would resolve one it has no rows on and come back "no data".
        var normalizedPatch = requestedPatch ?? await ResolveNewestPatchAsync(
            championId, opponentChampionId, position, queueId, bracketFilter, ct);

        var participants = db.MatchParticipants
            .AsNoTracking()
            .Where(p => p.ChampionId == championId && p.TeamPosition == position);

        if (bracketFilter is not null)
        {
            participants = participants.Where(p => bracketFilter.Contains(p.EloBracket));
        }

        // Shared with the newest-patch resolution and the composition recommender, so the readers of
        // "facing X" cannot drift apart.
        var keys = await MatchupParticipantQuery.Facing(db, participants, opponentChampionId, position, queueId, normalizedPatch)
            .Select(row => new { row.MatchId, row.ParticipantId, row.GameStartTimeUtc })
            // Newest first: when the cap bites, it keeps the games whose builds are current.
            .OrderByDescending(row => row.GameStartTimeUtc)
            .ThenBy(row => row.MatchId)
            .Take(MaxMatchupGames)
            .Select(row => new ParticipantKey(row.MatchId, row.ParticipantId))
            .ToListAsync(ct);

        // Past the full-match window the matchup is asked of the truncated seats, newest first under
        // the same cap. A match is live or truncated, never both, so no game counts twice.
        var truncated = keys.Count >= MaxMatchupGames
            ? []
            : await TruncatedMatchupQuery.Facing(db, championId, opponentChampionId, position, queueId, normalizedPatch, bracketFilter)
                .OrderByDescending(seat => seat.GameStartTimeUtc)
                .ThenBy(seat => seat.MatchId)
                .Take(MaxMatchupGames - keys.Count)
                .ToListAsync(ct);

        if (keys.Count == 0 && truncated.Count == 0)
        {
            // Null rather than an empty build list, so the caller says "no data" instead of rendering a
            // blank page that looks aggregated.
            return null;
        }

        // Unweighted: within a matchup no game is closer than another, unlike the composition search.
        var facts = keys.Count == 0
            ? []
            : await factsLoader.LoadAsync(keys, championId, position, weightFor: null, ct);
        facts.AddRange(truncated.Select(seat => TruncatedSeatFacts.From(seat)));

        var builds = LiveBuildVariationAggregator.Aggregate(facts);
        var wins = facts.Count(fact => fact.Win);

        logger.LogInformation(
            "champion-matchup-builds championId={ChampionId} opponentId={OpponentId} position={Position} "
            + "patch={Patch} elo={Elo} games={Games} builds={Builds}",
            championId, opponentChampionId, LogValue.SingleLine(position), LogValue.SingleLine(normalizedPatch) ?? "all",
            LogValue.SingleLine(resolvedBracket),
            facts.Count, builds.Count);

        return new ChampionResponse
        {
            ChampionId = championId,
            // The patch actually covered: the page reconciles its selector against it, and an empty string
            // would clear the filter.
            Patch = normalizedPatch ?? string.Empty,
            Position = position,
            EloBracket = resolvedBracket,
            // The slice is exactly the games asked for; thinness is carried by the game counts instead.
            EloCoverage = 1d,
            MinSampleMet = true,
            TotalGames = facts.Count,
            TotalWins = wins,
            Builds = builds,
        };
    }

    /// <summary>
    /// The newest patch this matchup was played on, live or truncated, or null when never played.
    /// One index-ordered read of the newest game on each side.
    /// </summary>
    private async Task<string?> ResolveNewestPatchAsync(
        int championId,
        int opponentChampionId,
        string position,
        int queueId,
        IReadOnlyList<string>? bracketFilter,
        CancellationToken ct)
    {
        var participants = db.MatchParticipants
            .AsNoTracking()
            .Where(p => p.ChampionId == championId && p.TeamPosition == position);

        if (bracketFilter is not null)
        {
            participants = participants.Where(p => bracketFilter.Contains(p.EloBracket));
        }

        var newestLive = await MatchupParticipantQuery.Facing(db, participants, opponentChampionId, position, queueId, patch: null)
            .OrderByDescending(row => row.GameStartTimeUtc)
            .Select(row => new { row.GameStartTimeUtc, row.GameVersion })
            .FirstOrDefaultAsync(ct);
        if (newestLive is not null)
        {
            // Retention only truncates matches older than the live window, so a live game is the newest.
            return PatchVersion.Normalize(newestLive.GameVersion);
        }

        var newestTruncated = await TruncatedMatchupQuery.Facing(db, championId, opponentChampionId, position, queueId, patch: null, bracketFilter)
            .OrderByDescending(seat => seat.GameStartTimeUtc)
            .Select(seat => seat.Patch)
            .FirstOrDefaultAsync(ct);

        return string.IsNullOrEmpty(newestTruncated) ? null : newestTruncated;
    }
}
