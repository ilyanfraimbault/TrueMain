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

namespace TrueMain.Services.Champions.Synergies;

public interface IChampionSynergyQueryService
{
    /// <summary>
    /// Lists the teammates a champion performs best with at a lane, ranked by synergy (observed
    /// minus expected win rate) rather than by raw pair win rate.
    /// </summary>
    /// <param name="scope">
    /// The champion at its lane. Patch and elo filter the pair rows and the baselines alike, so both
    /// describe one cohort; elo selects on the tracked player's rank, the side the aggregate is keyed
    /// on.
    /// </param>
    /// <param name="partnerPosition">
    /// Optional partner lane. Filters the returned pairs only: the reference point stays the whole
    /// scope, so narrowing never moves the numbers already listed.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Partners by synergy descending, with the champion's baseline and the cohort reference. Empty
    /// when no pair clears the games floor, or when the champion's own sample is too thin for an
    /// expected win rate to mean anything.
    /// </returns>
    Task<ChampionSynergiesResponse> GetSynergiesAsync(
        ChampionScope scope,
        string? partnerPosition,
        CancellationToken ct);

    /// <summary>
    /// Extends a duo to a trio: the third teammates that over- or under-performed what the three
    /// marginals predicted. Computed live from <c>match_participants</c> (the triple space is too
    /// sparse to pre-aggregate), so scoped to the retention window.
    /// </summary>
    /// <param name="scope">The queried champion at its lane; elo applies to its side, as for duos.</param>
    /// <param name="partnerChampionId">Riot champion id of the already-chosen partner.</param>
    /// <param name="partnerPosition">
    /// The partner's canonical position. A value equal to the scope's matches nothing, since a team
    /// fields one player per lane.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The duo's own games and win rate plus the qualifying third picks by synergy descending. An
    /// empty list is the normal answer for a rarely played duo.
    /// </returns>
    Task<ChampionTrioSynergiesResponse> GetTrioSynergiesAsync(
        ChampionScope scope,
        int partnerChampionId,
        string partnerPosition,
        CancellationToken ct);
}

/// <summary>
/// Champion synergies: the duo slice and its on-demand trio extension.
/// </summary>
/// <remarks>
/// Duos come from <c>champion_synergy_stats</c>, folded to the scope with the games floor on the
/// merged total, as <see cref="ChampionMatchupQueryService"/> reads matchups. Trios are computed live. Both score observed minus
/// expected win rate, expected built from the marginals in
/// <c>champion_synergy_baseline_stats</c> (the champion's rate, each ally's rate as a teammate,
/// and the cohort rate anchoring them). Every scope filter applies to the baselines too, so a
/// slice is never compared against a population it was not drawn from.
/// </remarks>
public sealed class ChampionSynergyQueryService(
    TrueMainDbContext db,
    IOptions<MainAnalysisOptions> options,
    IOptions<ChampionsListOptions> championsOptions,
    IChampionReadCache cache)
    : IChampionSynergyQueryService
{
    public Task<ChampionSynergiesResponse> GetSynergiesAsync(
        ChampionScope scope,
        string? partnerPosition,
        CancellationToken ct)
        => cache.GetOrComputeAsync(
            $"champions:synergies:{scope.CacheToken()}:{partnerPosition ?? "any"}",
            token => ComputeSynergiesAsync(scope, partnerPosition, token),
            ct);

    private async Task<ChampionSynergiesResponse> ComputeSynergiesAsync(
        ChampionScope scope,
        string? partnerPosition,
        CancellationToken ct)
    {
        var championId = scope.ChampionId;
        var position = scope.RequiredPosition;
        var normalizedPatch = scope.Patch;
        var bands = EloBracket.ResolveFilterOrEmpty(scope.EloBracket);
        var settings = championsOptions.Value;
        var minBaselineGames = settings.MinSynergyBaselineGames;

        var baselines = await ReadBaselinesAsync(normalizedPatch, bands, ct);
        var self = baselines.Self(championId, position);

        // The pairing floor scales with how much the champion is played, like the matchup one: an
        // absolute floor alone lets thin pairings top the list, worse here than on matchups since
        // synergy is a difference of two rates and carries both errors. The larger floor applies.
        var shareFloor = settings.MinSynergyPlayRate <= 0d
            ? 0
            : (int)Math.Ceiling(settings.MinSynergyPlayRate * self.Games);
        var minGames = Math.Max(settings.MinSynergyGames, shareFloor);

        var response = new ChampionSynergiesResponse
        {
            ChampionId = championId,
            Position = position,
            Patch = normalizedPatch,
            PartnerPosition = partnerPosition,
            MinGames = minGames,
            ChampionGames = self.Games,
            ChampionWinRate = self.WinRate,
            CohortWinRate = baselines.CohortWinRate,
        };

        // Without a usable baseline for the champion or its cohort every expected win rate would be
        // invented: return the sample sizes and no entries, so the caller can say why.
        if (baselines.CohortGames == 0 || self.Games < minBaselineGames)
        {
            return response;
        }

        var query = db.ChampionSynergyStats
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
        if (partnerPosition is not null)
        {
            query = query.Where(s => s.PartnerPosition == partnerPosition);
        }

        // Stored rows carry no floor: fold to the scope first, so the all-patches view floors on the
        // real total rather than on one slice.
        var rows = await query
            .GroupBy(s => new { s.PartnerChampionId, s.PartnerPosition })
            .Select(g => new
            {
                g.Key.PartnerChampionId,
                g.Key.PartnerPosition,
                Games = g.Sum(x => x.Games),
                Wins = g.Sum(x => x.Wins),
            })
            .Where(x => x.Games >= minGames)
            .ToListAsync(ct);

        var selfWinRate = self.WinRate;
        var partners = new List<ChampionSynergyEntry>(rows.Count);

        foreach (var row in rows)
        {
            var ally = baselines.Ally(row.PartnerChampionId, row.PartnerPosition);
            if (ally.Games < minBaselineGames)
            {
                continue;
            }

            // A pairing can clear every floor and still be a role-detection artefact; nobody can act on a
            // duo whose other half does not exist at that lane.
            if (!baselines.IsRealLane(
                row.PartnerChampionId, row.PartnerPosition, settings.MinSynergyPartnerLanePlayRate))
            {
                continue;
            }

            var allyWinRate = ally.WinRate;
            var observed = RateMath.Rate(row.Wins, row.Games);
            var expected = baselines.ExpectedWinRate(selfWinRate, [allyWinRate]);

            partners.Add(new ChampionSynergyEntry
            {
                PartnerChampionId = row.PartnerChampionId,
                PartnerPosition = row.PartnerPosition,
                Games = row.Games,
                Wins = row.Wins,
                WinRate = observed,
                PlayRate = RateMath.Rate(row.Games, self.Games),
                PartnerBaselineGames = ally.Games,
                PartnerBaselineWinRate = allyWinRate,
                ExpectedWinRate = expected,
                Synergy = observed - expected,
            });
        }

        return response with
        {
            // (champion, lane) makes the order total: synergy values collide at these sample sizes, and a
            // list that reshuffles between identical requests reads as a data change.
            Partners = partners
                .OrderByDescending(p => p.Synergy)
                .ThenBy(p => p.PartnerChampionId)
                .ThenBy(p => p.PartnerPosition, StringComparer.Ordinal)
                .ToList(),
        };
    }

    public Task<ChampionTrioSynergiesResponse> GetTrioSynergiesAsync(
        ChampionScope scope,
        int partnerChampionId,
        string partnerPosition,
        CancellationToken ct)
        => cache.GetOrComputeAsync(
            $"champions:synergies-trio:{scope.CacheToken()}:{partnerChampionId}:{partnerPosition}",
            token => ComputeTrioSynergiesAsync(scope, partnerChampionId, partnerPosition, token),
            ct);

    private async Task<ChampionTrioSynergiesResponse> ComputeTrioSynergiesAsync(
        ChampionScope scope,
        int partnerChampionId,
        string partnerPosition,
        CancellationToken ct)
    {
        var championId = scope.ChampionId;
        var position = scope.RequiredPosition;
        var normalizedPatch = scope.Patch;
        var bands = EloBracket.ResolveFilterOrEmpty(scope.EloBracket);
        var minGames = championsOptions.Value.MinSynergyTrioGames;
        var minBaselineGames = championsOptions.Value.MinSynergyBaselineGames;

        // Same queue as the sibling champion reads, so the trio comes from the duo aggregate's population.
        var queueId = (int)options.Value.QueueId;

        // The champion side: the cohort rows the duo aggregate was folded over.
        // IX_match_participants_champion_position_tracked serves this seek.
        var championRows = ChampionCohort.Members(db, queueId, normalizedPatch)
            .Where(p1 => p1.ChampionId == championId && p1.TeamPosition == position);

        if (bands is not null)
        {
            championRows = championRows.Where(p1 => bands.Contains(p1.EloBracket));
        }

        // Narrow to the duo's shared games before the third dimension, so the query is bounded by the
        // pair's game count rather than the champion's.
        var pairRows = championRows.Where(p1 => db.MatchParticipants.Any(p2 =>
            p2.MatchId == p1.MatchId
            && p2.TeamId == p1.TeamId
            && p2.ChampionId == partnerChampionId
            && p2.TeamPosition == partnerPosition));

        // One constant group, so one row at most; First would make EF warn about an unordered set.
        var pair = await pairRows
            .GroupBy(_ => 1)
            .Select(g => new { Games = g.Count(), Wins = g.Sum(x => x.Win ? 1 : 0) })
            .SingleOrDefaultAsync(ct);

        var pairGames = pair?.Games ?? 0;
        var pairWins = pair?.Wins ?? 0;

        var response = new ChampionTrioSynergiesResponse
        {
            ChampionId = championId,
            Position = position,
            PartnerChampionId = partnerChampionId,
            PartnerPosition = partnerPosition,
            Patch = normalizedPatch,
            MinGames = minGames,
            PairGames = pairGames,
            PairWins = pairWins,
            PairWinRate = RateMath.Rate(pairWins, pairGames),
        };

        // A duo under the trio floor cannot have a third pick above it: skip the join and the baselines.
        if (pairGames < minGames)
        {
            return response;
        }

        var rows = await pairRows
            .SelectMany(
                p1 => db.MatchParticipants.Where(p3 =>
                    p3.MatchId == p1.MatchId
                    && p3.TeamId == p1.TeamId
                    && p3.TeamPosition != p1.TeamPosition
                    && p3.TeamPosition != partnerPosition
                    // A third teammate on a garbage TeamPosition is not offered.
                    && ChampionCohort.CanonicalPositions.Contains(p3.TeamPosition)),
                (p1, p3) => new { p3.ChampionId, p3.TeamPosition, p1.Win })
            .GroupBy(x => new { x.ChampionId, x.TeamPosition })
            .Select(g => new
            {
                g.Key.ChampionId,
                g.Key.TeamPosition,
                Games = g.Count(),
                Wins = g.Sum(x => x.Win ? 1 : 0),
            })
            .Where(x => x.Games >= minGames)
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return response;
        }

        var baselines = await ReadBaselinesAsync(normalizedPatch, bands, ct);
        var self = baselines.Self(championId, position);
        var partnerBaseline = baselines.Ally(partnerChampionId, partnerPosition);

        if (baselines.CohortGames == 0
            || self.Games < minBaselineGames
            || partnerBaseline.Games < minBaselineGames)
        {
            return response;
        }

        var selfWinRate = self.WinRate;
        var partnerWinRate = partnerBaseline.WinRate;
        var completions = new List<ChampionTrioSynergyEntry>(rows.Count);

        foreach (var row in rows)
        {
            var third = baselines.Ally(row.ChampionId, row.TeamPosition);
            if (third.Games < minBaselineGames)
            {
                continue;
            }

            // Same role check as duos, but no share floor: a trio's sample is a subset of its duo's, and a
            // share of the pair's games would leave almost every duo with no third pick (which is also why
            // MinSynergyTrioGames sits below MinSynergyGames).
            if (!baselines.IsRealLane(
                row.ChampionId, row.TeamPosition, championsOptions.Value.MinSynergyPartnerLanePlayRate))
            {
                continue;
            }

            var thirdWinRate = third.WinRate;
            var observed = RateMath.Rate(row.Wins, row.Games);
            var expected = baselines.ExpectedWinRate(selfWinRate, [partnerWinRate, thirdWinRate]);

            completions.Add(new ChampionTrioSynergyEntry
            {
                ChampionId = row.ChampionId,
                Position = row.TeamPosition,
                Games = row.Games,
                Wins = row.Wins,
                WinRate = observed,
                BaselineGames = third.Games,
                BaselineWinRate = thirdWinRate,
                ExpectedWinRate = expected,
                Synergy = observed - expected,
            });
        }

        return response with
        {
            // Same total order as the duo list, for the same reason.
            Completions = completions
                .OrderByDescending(c => c.Synergy)
                .ThenBy(c => c.ChampionId)
                .ThenBy(c => c.Position, StringComparer.Ordinal)
                .ToList(),
        };
    }

    /// <summary>
    /// Loads every marginal win rate in the scope in one round trip. Reading the whole scope (a
    /// bounded, pre-aggregated table) beats building IN lists, which the trio path would need twice.
    /// </summary>
    private async Task<SynergyBaselineSet> ReadBaselinesAsync(
        string? normalizedPatch,
        IReadOnlyCollection<string>? bands,
        CancellationToken ct)
    {
        var query = db.ChampionSynergyBaselineStats.AsNoTracking();
        if (normalizedPatch is not null)
        {
            query = query.Where(b => b.Patch == normalizedPatch);
        }
        if (bands is not null)
        {
            query = query.Where(b => bands.Contains(b.EloBracket));
        }

        var rows = await query
            .GroupBy(b => new { b.Side, b.ChampionId, b.TeamPosition })
            .Select(g => new SynergyBaselineRow(
                g.Key.Side,
                g.Key.ChampionId,
                g.Key.TeamPosition,
                g.Sum(x => x.Games),
                g.Sum(x => x.Wins)))
            .ToListAsync(ct);

        return SynergyBaselineSet.From(rows);
    }
}
