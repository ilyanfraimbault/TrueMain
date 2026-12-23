using Data.Entities;
using Data.Pipeline;
using Ingestor.Persistence;
using Ingestor.Options;
using Ingestor.Processes.Components.Coverage;
using Ingestor.Processes.Components.IncrementalFolds;
using Ingestor.Processes.Components.Intake;
using Ingestor.Processes.Summaries;
using Microsoft.Extensions.Options;

namespace Ingestor.Processes;

[PipelineStep(JobMode.ScoringOnly)]
public sealed class ScoringProcess(
    ILogger<ScoringProcess> logger,
    IDataSessionFactory sessionFactory,
    IChampionCoverageProvider coverageProvider,
    TimeProvider timeProvider,
    IOptions<ScoringOptions> scoringOptions,
    IOptions<MatchIngestionOptions> matchIngestionOptions,
    IOptions<IntakeOptions> intakeOptions) : IIngestorProcess
{
    public async Task<IProcessRunSummary?> RunCoreAsync(RunInput input, CancellationToken ct)
    {
        var scoring = scoringOptions.Value;

        await using var session = await sessionFactory.CreateAsync(ct);
        var coverage = await coverageProvider.GetSnapshotAsync(session, ct);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var scoringResult = await ScoreCandidatesAsync(session, scoring, coverage, nowUtc, ct);
        if (scoringResult.TotalScored == 0)
        {
            return new NoWorkSummary("No new candidates to score.", 0);
        }

        // Sized by the claim, not by the ladder: promoting more per cycle than the claim can absorb only
        // deepens a queue whose head never moves. Scoring:TopNPerPlatform stays the explicit ceiling; this
        // is the dynamic cap underneath it.
        var matchIngestion = matchIngestionOptions.Value;
        var promotionCap = IntakeCapacity.PromotionCapPerPlatform(
            matchIngestion,
            intakeOptions.Value,
            matchIngestion.Platforms.Count,
            scoring.TopNPerPlatform);

        logger.LogInformation(
            "Promotion cap per platform: {Cap} (claim capacity {Capacity} new account(s)/cycle x headroom {Headroom} over {Platforms} platform(s), ceiling Scoring:TopNPerPlatform={TopN}).",
            promotionCap,
            IntakeCapacity.NewCandidateSlotsPerCycle(matchIngestion),
            intakeOptions.Value.PromotionHeadroomFactor,
            matchIngestion.Platforms.Count,
            scoring.TopNPerPlatform);

        var platformSummaries = await PromoteTopCandidatesAsync(session, coverage, promotionCap, scoringResult.ScoredByPlatform, ct);
        return BuildSuccessPayload(platformSummaries, promotionCap);
    }

    private static async Task<ScoringResult> ScoreCandidatesAsync(
        IDataSession session,
        ScoringOptions scoring,
        ChampionCoverageSnapshot coverage,
        DateTime nowUtc,
        CancellationToken ct)
    {
        var result = new ScoringResult();

        // Capped per run like the aggregation folds (0 = drain everything): harvest inserts many candidates
        // per run and resets refreshed Scored candidates back to New, so an uncapped drain can spend a whole
        // tick scoring a backlog that refills next cycle anyway. The rest is picked up by the next run.
        await IncrementalMatchFold.DrainAsync(
            Math.Max(1, scoring.BatchSize),
            Math.Max(0, scoring.MaxCandidatesPerRun),
            async (take, token) =>
            {
                var scoredByPlatform = await ScoreCandidatesBatchAsync(session, scoring, coverage, nowUtc, take, token);
                var scored = 0;
                foreach (var (platformId, count) in scoredByPlatform)
                {
                    scored += count;
                    result.ScoredByPlatform[platformId] = result.ScoredByPlatform.GetValueOrDefault(platformId) + count;
                }

                result.TotalScored += scored;
                return scored;
            },
            ct);

        return result;
    }

    /// <summary>
    /// Scores one batch and returns its per-platform counts, not the entities, so nothing survives the
    /// <c>ClearTracking</c> below.
    /// </summary>
    private static async Task<Dictionary<string, int>> ScoreCandidatesBatchAsync(
        IDataSession session,
        ScoringOptions scoring,
        ChampionCoverageSnapshot coverage,
        DateTime nowUtc,
        int batchSize,
        CancellationToken ct)
    {
        var candidates = await session.MainCandidates.GetNewBatchAsync(batchSize, ct);
        if (candidates.Count == 0)
        {
            return [];
        }

        var scoredByPlatform = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates)
        {
            candidate.Score = ComputeScore(candidate, scoring, coverage, nowUtc);
            candidate.Status = MainCandidateStatus.Scored;
            candidate.ScoredAtUtc = nowUtc;
            scoredByPlatform[candidate.PlatformId] = scoredByPlatform.TryGetValue(candidate.PlatformId, out var count)
                ? count + 1
                : 1;
        }

        await session.SaveChangesAsync(ct);

        // Drain the change tracker between batches: otherwise each SaveChanges re-runs DetectChanges over
        // every entity the run ever touched, quadratic in the number of batches. Safe because the batch is
        // re-read each time and nothing loaded before the clear is touched after it (the caller gets counts,
        // PromoteTopCandidatesAsync loads its own candidates).
        session.ClearTracking();
        return scoredByPlatform;
    }

    private static async Task<List<ScoringPlatformSummary>> PromoteTopCandidatesAsync(
        IDataSession session,
        ChampionCoverageSnapshot coverage,
        int promotionCap,
        IReadOnlyDictionary<string, int> scoredByPlatform,
        CancellationToken ct)
    {
        var platformSummaries = new List<ScoringPlatformSummary>();

        // Depth over breadth: a champion already at the coverage target needs another main less than an
        // under-covered one, so its candidates only take the top-N slots the others leave. A priority, not a
        // filter: with a small scored pool a saturated champion still gets promoted rather than wasting the
        // platform's queue. Saturation is read per platform: a champion covered on one region is not covered
        // on another.
        foreach (var platformId in scoredByPlatform.Keys.Order(StringComparer.OrdinalIgnoreCase))
        {
            var queuedCandidates = await QueueTopCandidatesByPlatformAsync(
                session,
                platformId,
                promotionCap,
                coverage.SaturatedChampionIdsFor(platformId).ToList(),
                ct);
            var scoredCount = scoredByPlatform[platformId];

            platformSummaries.Add(new ScoringPlatformSummary(platformId, scoredCount, queuedCandidates.Count));
        }

        return platformSummaries;
    }

    private static async Task<IReadOnlyList<MainCandidate>> QueueTopCandidatesByPlatformAsync(
        IDataSession session,
        string platformId,
        int promotionCap,
        IReadOnlyCollection<int> saturatedChampionIds,
        CancellationToken ct)
    {
        var queuedCandidates = await session.MainCandidates
            .GetScoredByPlatformAsync(platformId, promotionCap, saturatedChampionIds, ct);
        foreach (var candidate in queuedCandidates)
        {
            candidate.Status = MainCandidateStatus.Queued;
        }

        await session.SaveChangesAsync(ct);
        return queuedCandidates;
    }

    private static ScoringSummary BuildSuccessPayload(
        IEnumerable<ScoringPlatformSummary> platformSummaries,
        int promotionCap)
    {
        return new ScoringSummary(platformSummaries.ToList(), promotionCap);
    }

    private sealed class ScoringResult
    {
        public int TotalScored { get; set; }
        public Dictionary<string, int> ScoredByPlatform { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private static double ComputeScore(
        MainCandidate candidate,
        ScoringOptions scoring,
        ChampionCoverageSnapshot coverage,
        DateTime nowUtc)
    {
        var maxLastPlayDays = scoring.MaxLastPlayDays <= 0 ? 1 : scoring.MaxLastPlayDays;
        var topN = scoring.TopChampionsPerAccount <= 0 ? 10 : scoring.TopChampionsPerAccount;

        var recencyDays = Math.Max(0, (nowUtc - candidate.LastPlayTimeUtc).TotalDays);
        var recencyScore = Clamp(1 - recencyDays / maxLastPlayDays, 0, 1);

        var recencyWeight = scoring.RecencyWeight;
        var rankWeight = scoring.RankWeight;
        var pointsWeight = scoring.PointsWeight;
        var scarcityWeight = Math.Max(0, scoring.ScarcityWeight);
        var scarcityScore = coverage.Deficit(candidate.PlatformId, candidate.ChampionId);

        // Startup validation guarantees the four weights sum to > 0 (Scoring options); a bypassed validator
        // is a wiring fault, not a case to rank around.
        if (recencyWeight + rankWeight + pointsWeight + scarcityWeight <= 0)
        {
            throw new InvalidOperationException(
                "Scoring weights must sum to more than 0; startup validation should have rejected this configuration.");
        }

        // Harvested candidates have no mastery rank/points, only observed games from orphan participant
        // rows. They reuse the combined rank+points weight as a single observed-games merit term, keeping the
        // same denominator (and 0-100 scale) as ladder candidates. The sample is a biased prior, not a main
        // verdict; confirmation comes from history ingestion + MainAnalysis.
        //
        // Only ObservedGames feeds the merit. ObservedWins is persisted for the candidate read model but is
        // not a scoring input: weighting a biased sample's winrate would over-fit it.
        if (candidate.Source == MainCandidateSource.Harvest)
        {
            // Defensive only: startup validation guarantees HarvestObservedGamesLogNormalizer > 0. The fallback
            // keeps a unit test that bypasses validation from dividing by 0.
            var normalizer = scoring.HarvestObservedGamesLogNormalizer <= 0 ? 1.5 : scoring.HarvestObservedGamesLogNormalizer;
            var observedScore = Clamp(Math.Log10(candidate.ObservedGames + 1) / normalizer, 0, 1);
            var meritWeight = rankWeight + pointsWeight;

            return ComputeWeightedScore(
                recencyWeight, recencyScore,
                meritWeight, observedScore,
                scarcityWeight, scarcityScore);
        }

        var rankScore = (topN + 1 - candidate.ChampionRankInMasteryTop) / (double)topN;
        rankScore = Clamp(rankScore, 0, 1);

        // Defensive only, like the harvest normalizer above.
        var pointsNormalizer = scoring.ChampionPointsLogNormalizer <= 0 ? 6.0 : scoring.ChampionPointsLogNormalizer;
        var pointsScore = Clamp(Math.Log10(candidate.ChampionPoints + 1) / pointsNormalizer, 0, 1);

        return ComputeWeightedScore(
            recencyWeight, recencyScore,
            rankWeight, rankScore,
            pointsWeight, pointsScore,
            scarcityWeight, scarcityScore);
    }

    /// <summary>
    /// Weighted blend of the ladder terms (recency, rank, points, scarcity) on a 0-100 scale, normalised
    /// by the weight sum. Single source of the weighted-sum arithmetic: the harvest branch reaches it
    /// through the three-term overload below.
    /// </summary>
    /// <remarks>
    /// Including scarcityWeight in the denominator is deliberate: it compresses covered-champion scores
    /// proportionally, which gives under-covered champions their relative boost (a fully-covered champion
    /// cannot reach 100). ScarcityWeight is validated at startup to not exceed the combined merit weights,
    /// so scarcity cannot outweigh merit.
    /// </remarks>
    private static double ComputeWeightedScore(
        double recencyWeight, double recencyScore,
        double rankWeight, double rankScore,
        double pointsWeight, double pointsScore,
        double scarcityWeight, double scarcityScore)
    {
        var weightSum = recencyWeight + rankWeight + pointsWeight + scarcityWeight;

        // Defensive only: ComputeScore already throws when the weights sum to <= 0. It stays as the
        // formula's own divide-by-zero guard.
        if (weightSum <= 0)
        {
            return 0;
        }

        return 100 * ((recencyWeight / weightSum) * recencyScore
                      + (rankWeight / weightSum) * rankScore
                      + (pointsWeight / weightSum) * pointsScore
                      + (scarcityWeight / weightSum) * scarcityScore);
    }

    /// <summary>
    /// Three-term form for candidates whose merit is a single signal (harvest: observed games),
    /// so they land on the same 0-100 scale as ladder candidates.
    /// </summary>
    /// <remarks>
    /// The merit term takes the rank slot with a zero-weight points term, keeping the denominator at
    /// recency + merit + scarcity. Not the mirror operation: collapsing the ladder's rank + points into a
    /// blended merit would divide by rankWeight + pointsWeight, and a valid configuration may set both to
    /// 0, yielding NaN.
    /// </remarks>
    private static double ComputeWeightedScore(
        double recencyWeight, double recencyScore,
        double meritWeight, double meritScore,
        double scarcityWeight, double scarcityScore)
    {
        return ComputeWeightedScore(
            recencyWeight, recencyScore,
            meritWeight, meritScore,
            0, 0,
            scarcityWeight, scarcityScore);
    }

    private static double Clamp(double value, double min, double max)
    {
        if (value < min)
        {
            return min;
        }

        return value > max ? max : value;
    }

}
