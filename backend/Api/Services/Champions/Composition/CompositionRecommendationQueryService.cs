using Core.Lol.Ranking;
using TrueMain.ReadModels.Champions;
using TrueMain.Services.Champions.Scopes;

namespace TrueMain.Services.Champions.Composition;

/// <summary>
/// Facade of the composition-based build recommender: top-K similarity selection and
/// win-weighted aggregation behind one cache.
/// </summary>
public interface ICompositionRecommendationQueryService
{
    Task<CompositionBuildResponse> GetAsync(
        CompositionSearchCriteria criteria,
        CancellationToken ct);

    /// <summary>
    /// One page of the games that selection picked, in selection order: the provenance behind the
    /// recommendation. Reuses the cached selection.
    /// </summary>
    Task<CompositionBuildGamesResponse> GetGamesAsync(
        CompositionSearchCriteria criteria,
        PageRequest paging,
        CancellationToken ct);
}

/// <summary>
/// Orchestrates the two composition stages, selection (<see cref="ICompositionMatchQueryService"/>)
/// then aggregation (<see cref="ICompositionBuildQueryService"/>), behind the champion read cache
/// keyed on the normalised request.
/// </summary>
/// <remarks>
/// The cache is load-bearing: the selection scan is live over match_participants, and a lobby
/// theorycrafting repeats identical drafts. The selection is cached apart from the response, so
/// the provenance drawer pages it without re-scanning and the recommendation payload stays free of
/// match rows.
/// </remarks>
public sealed class CompositionRecommendationQueryService(
    ICompositionMatchQueryService matchQueryService,
    ICompositionBuildQueryService buildQueryService,
    ICompositionGamesQueryService gamesQueryService,
    ICompositionLaneOutcomeQueryService laneQueryService,
    IChampionReadCache cache)
    : ICompositionRecommendationQueryService
{
    /// <summary>Page size of the provenance listing when the caller passes none.</summary>
    private const int DefaultGamesPageSize = 10;

    /// <summary>
    /// Ceiling on the provenance page size: hydration grades every participant
    /// of every listed match, so the page size is what bounds its cost.
    /// </summary>
    private const int MaxGamesPageSize = 25;

    public Task<CompositionBuildResponse> GetAsync(
        CompositionSearchCriteria criteria,
        CancellationToken ct)
    {
        var bracketToken = EloBracket.ResolveToken(criteria.EloBracket);

        return cache.GetOrComputeAsync(
            BuildCacheKey(criteria, bracketToken),
            token => ComputeAsync(criteria, bracketToken, token),
            ct);
    }

    private async Task<CompositionBuildResponse> ComputeAsync(
        CompositionSearchCriteria criteria,
        string bracketToken,
        CancellationToken ct)
    {
        var matches = await GetMatchesAsync(criteria, bracketToken, ct);
        var build = await buildQueryService.AggregateAsync(
            criteria.ChampionId, criteria.Position, matches.Matches, matches.MaxPossibleScore, ct);
        // Judged over the selection itself, so every cell of the stat line counts the same games. A
        // truncated game kept no timeline, so the lane reads the live ones and prints how many.
        var lane = await laneQueryService.GetAsync(
            criteria.Position, [.. matches.Matches.Where(match => !match.IsTruncated)], ct);

        var response = new CompositionBuildResponse
        {
            ChampionId = criteria.ChampionId,
            Position = criteria.Position,
            Patch = matches.Patch,
            EloBracket = bracketToken,
            MatchupRequested = matches.MatchupRequested,
            MatchupFound = matches.MatchupFound,
            Confidence = new CompositionConfidenceReadModel
            {
                SampleSize = build.GamesConsidered,
                CandidatePoolSize = matches.CandidatePoolSize,
                TruemainGameCount = matches.TruemainGameCount,
                MaxPossibleScore = matches.MaxPossibleScore,
                MeanSimilarity = matches.MeanSimilarity,
            },
            Lane = lane,
            Build = build,
        };

        return response;
    }

    public async Task<CompositionBuildGamesResponse> GetGamesAsync(
        CompositionSearchCriteria criteria,
        PageRequest paging,
        CancellationToken ct)
    {
        var bracketToken = EloBracket.ResolveToken(criteria.EloBracket);
        var matches = await GetMatchesAsync(criteria, bracketToken, ct);

        var effective = paging.Normalize(DefaultGamesPageSize, MaxGamesPageSize);

        // The selection order is the answer (mains, similarity, recency): a plain slice, never re-sorted.
        // A truncated game has no row to list.
        var listable = matches.Matches.Where(match => !match.IsTruncated).ToList();
        var slice = listable
            .Skip(effective.Skip)
            .Take(effective.PageSize)
            .ToList();

        return new CompositionBuildGamesResponse
        {
            ChampionId = criteria.ChampionId,
            Position = criteria.Position,
            Patch = matches.Patch,
            Page = effective.Page,
            PageSize = effective.PageSize,
            Total = listable.Count,
            TruncatedGames = matches.Matches.Count - listable.Count,
            MaxPossibleScore = matches.MaxPossibleScore,
            Games = await gamesQueryService.HydrateAsync(slice, ct),
        };
    }

    /// <summary>
    /// The selection stage behind its own cache entry, so a recommendation and
    /// its provenance listing scan match_participants once between them.
    /// </summary>
    private Task<CompositionMatchesResult> GetMatchesAsync(
        CompositionSearchCriteria criteria,
        string bracketToken,
        CancellationToken ct)
        => cache.GetOrComputeAsync(
            BuildCacheKey(criteria, bracketToken) + ":matches",
            token => matchQueryService.FindTopMatchesAsync(criteria, token),
            ct);

    /// <summary>
    /// Deterministic key over the normalised criteria: slots are sorted by
    /// position so the same draft always hits the same entry regardless of the
    /// order the caller listed the picks in.
    /// </summary>
    private static string BuildCacheKey(CompositionSearchCriteria criteria, string bracketToken)
    {
        static string Slots(IReadOnlyDictionary<string, int> slots)
            => string.Join(
                ',',
                slots
                    .OrderBy(s => s.Key, StringComparer.Ordinal)
                    .Select(s => $"{s.Key}={s.Value}"));

        return "champions:composition-build:"
            + $"{criteria.ChampionId}:{criteria.Position}:{criteria.Patch ?? "all"}:{bracketToken}:"
            + $"A[{Slots(criteria.Allies)}]:E[{Slots(criteria.Enemies)}]:P[{criteria.Puuid}]";
    }
}
