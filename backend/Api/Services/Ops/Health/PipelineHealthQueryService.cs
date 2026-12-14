using Core.Lol.Patches;
using Core.Options;
using Data;
using Data.Entities;
using Data.Ops.Mongo;
using Data.Pipeline;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.DataQuality;
using TrueMain.Services.Ops.Database;

namespace TrueMain.Services.Ops.Health;

/// <summary>
/// The operator cockpit's one call. Measures what only it measures (raw-data freshness per
/// platform and the two pipeline gaps) and composes the signals that have panels of their own by
/// calling those panels' services rather than re-querying their tables.
/// </summary>
/// <remarks>
/// Composing rather than re-measuring is the design: a cockpit that re-implemented the
/// ingestion-lag thresholds would drift from <c>/data-quality</c>, and the tile linking there would
/// lie.
/// </remarks>
public sealed class PipelineHealthQueryService(
    TrueMainDbContext db,
    IProcessRunStore processRunStore,
    DataQualityDetectorsQueryService dataQualityDetectors,
    DbStorageHistoryQueryService storageHistory,
    RegionBalanceQueryService regionBalance,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    IOptions<PipelineHealthOptions> pipelineHealthOptions,
    IOptions<StorageHistoryOptions> storageHistoryOptions,
    TimeProvider timeProvider,
    IHostEnvironment environment,
    Measurements<PipelineHealthQueryService> measurements)
{
    private static readonly string[] ProcessNames =
    [
        PipelineCatalog.Discovery.Name,
        PipelineCatalog.Scoring.Name,
        PipelineCatalog.MatchIngestion.Name,
        PipelineCatalog.MainAnalysis.Name,
        PipelineCatalog.EloBracketEnrichment.Name,
        PipelineCatalog.PatternAggregation.Name,
        PipelineCatalog.MatchupAggregation.Name,
        PipelineCatalog.AccountRefresh.Name,
        PipelineCatalog.MatchDataRetention.Name
    ];

    public async Task<PipelineHealthReadModel> GetAsync(CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var queueId = (int)mainAnalysisOptions.Value.QueueId;

        var processes = await BuildProcessesAsync(nowUtc, ct);
        var rawData = await BuildRawDataAsync(queueId, ct);
        var gaps = await BuildGapsAsync(rawData, ct);
        var balance = await SafeRegionBalanceAsync(nowUtc, ct);

        // Each composed signal is wrapped: one broken sub-signal degrades to its own `unknown` with the
        // reason, never blinding the others or failing the page. The detectors run once and feed two
        // tiles; running them twice would double the most expensive part of this call.
        var detectorSignals = await SafeDetectorSignalsAsync(ct);

        var signals = PipelineHealthEvaluator.OrderBySeverity(
        [
            PipelineHealthEvaluator.EvaluateProcesses(processes, nowUtc),
            ..detectorSignals,
            await SafeSignalAsync(
                "diskForecast",
                "Disk forecast",
                "/database",
                async () => PipelineHealthEvaluator.EvaluateDiskForecast(
                    await storageHistory.GetAsync(null, ct),
                    storageHistoryOptions.Value.DiskCapacityBytes,
                    nowUtc,
                    pipelineHealthOptions.Value),
                ct)
        ]);

        var (status, headline) = PipelineHealthEvaluator.Rollup(signals);

        return new PipelineHealthReadModel
        {
            Status = status,
            Headline = headline,
            EvaluatedAtUtc = nowUtc,
            Signals = signals,
            Processes = processes,
            RawData = rawData,
            Gaps = gaps,
            RegionBalance = balance
        };
    }

    private async Task<IReadOnlyList<ProcessHealthReadModel>> BuildProcessesAsync(
        DateTime nowUtc,
        CancellationToken ct)
    {
        // The latest run per process, in one grouped pass.
        var latestRuns = await processRunStore.GetLatestPerProcessAsync(
            ProcessNames, onlySuccesses: false, ct);

        // The all-time rollup carries what the latest run cannot: when the process last succeeded.
        // Unbounded on purpose, so a process that last worked months ago does not report the same null
        // as one that never worked.
        var rollups = await processRunStore.GetRollupsAsync(processName: null, windowStart: null, nowUtc, ct);

        var sanitizeErrors = environment.IsProduction();
        var processes = new List<ProcessHealthReadModel>(ProcessNames.Length);

        foreach (var processName in ProcessNames)
        {
            var run = latestRuns.FirstOrDefault(candidate => candidate.ProcessName == processName);
            if (run is null)
            {
                processes.Add(new ProcessHealthReadModel
                {
                    ProcessName = processName
                });
                continue;
            }

            var rollup = rollups.FirstOrDefault(candidate => candidate.ProcessName == processName);
            var effectiveStatus = ProcessRunStaleness.EffectiveStatus(
                run.Status, run.LastHeartbeatAtUtc, nowUtc);

            // Ask for the streak only when the latest run did not settle healthily: zero extra queries on a
            // healthy pipeline. Skipped is healthy (a cadence guard declining to run is the guard working),
            // and so is Cancelled (the host asked it to stop, as on a redeploy). A Running latest run keeps
            // the streak it is retrying. The count judges each run on its effective status, so a dead host's
            // stale Running row counts toward the streak.
            var settledHealthy = effectiveStatus.IsTerminal() && !effectiveStatus.CountsAsFailure();
            var consecutiveFailures = settledHealthy
                ? 0
                : await processRunStore.CountFailuresSinceAsync(
                    processName, rollup?.LastSuccessAtUtc, nowUtc, ct);

            processes.Add(new ProcessHealthReadModel
            {
                ProcessName = run.ProcessName,
                Status = effectiveStatus,
                LastStartedAtUtc = run.StartedAtUtc,
                LastFinishedAtUtc = run.FinishedAtUtc,
                LastSuccessAtUtc = rollup?.LastSuccessAtUtc,
                ConsecutiveFailures = (int)Math.Min(consecutiveFailures, int.MaxValue),
                DurationMs = run.DurationMs,
                Error = SanitizeError(run.Error, sanitizeErrors)
            });
        }

        return processes;
    }

    private async Task<RawDataFreshnessReadModel> BuildRawDataAsync(int queueId, CancellationToken ct)
    {
        var queueScopedMatches = db.Matches
            .AsNoTracking()
            .Where(match => match.QueueId == queueId);

        // The latest start per platform as one GROUP BY joined back, rather than a correlated subquery
        // per row. Ties keep every matching row; the GroupBy downstream resolves them deterministically.
        var latestStartByPlatform = queueScopedMatches
            .GroupBy(match => match.PlatformId)
            .Select(group => new
            {
                PlatformId = group.Key,
                LatestStart = group.Max(match => match.GameStartTimeUtc)
            });

        var latestMatchesByPlatform = await queueScopedMatches
            .Join(
                latestStartByPlatform,
                match => new { match.PlatformId, Start = match.GameStartTimeUtc },
                latest => new { latest.PlatformId, Start = latest.LatestStart },
                (match, _) => new
                {
                    match.Id,
                    match.PlatformId,
                    match.GameStartTimeUtc,
                    match.GameVersion
                })
            .OrderBy(match => match.PlatformId)
            .ThenByDescending(match => match.GameStartTimeUtc)
            .ThenByDescending(match => match.Id)
            .ToListAsync(ct);

        var platformFreshness = latestMatchesByPlatform
            .GroupBy(match => match.PlatformId)
            .Select(group =>
            {
                var latestMatch = group.First();

                return new PlatformRawDataFreshnessReadModel
                {
                    PlatformId = group.Key,
                    LatestMatchStartAtUtc = latestMatch.GameStartTimeUtc,
                    LatestPatchVersion = PatchVersion.Normalize(latestMatch.GameVersion)
                };
            })
            .ToList();

        var counts = await SafeRawCorpusEstimatesAsync(ct);

        return new RawDataFreshnessReadModel
        {
            QueueId = queueId,
            RawMatchCount = counts.Matches,
            RawParticipantCount = counts.Participants,
            CountsUnknownReason = counts.UnknownReason,
            Platforms = platformFreshness
        };
    }

    /// <summary>
    /// The raw-corpus totals as planner estimates (<see cref="RawCorpusEstimates"/>): the exact
    /// participant count was the most expensive read of the evaluation, for a figure no signal is
    /// judged from.
    /// </summary>
    /// <remarks>
    /// Degraded like a signal: a failed read costs this block its numbers, never the cockpit.
    /// </remarks>
    private async Task<RawCorpusEstimates> SafeRawCorpusEstimatesAsync(CancellationToken ct)
    {
        var estimates = await measurements.TryAsync(
            "Pipeline-health raw-corpus estimates", () => RawCorpusEstimates.ReadAsync(db, ct), ct);
        return estimates.IsMeasured ? estimates.Value! : new RawCorpusEstimates(null, null, estimates.UnknownReason);
    }

    private async Task<PipelineGapReadModel> BuildGapsAsync(
        RawDataFreshnessReadModel rawData,
        CancellationToken ct)
    {
        // Nullable all the way: collapsing "no scoped match" to 0001-01-01 would report an absurd lag.
        var latestScopedRawMatchStartAtUtc = rawData.Platforms
            .Select(platform => platform.LatestMatchStartAtUtc)
            .Where(timestamp => timestamp.HasValue)
            .OrderByDescending(timestamp => timestamp!.Value)
            .FirstOrDefault();

        var latestChampionDataSignal = await db.MainChampionStats
            .AsNoTracking()
            .Select(stat => (DateTime?)stat.CalculatedAtUtc)
            .MaxAsync(ct);

        // The newest successful finish of each side, not the newest run: a failed MatchIngestion says
        // nothing about how far MainAnalysis trails the data it has.
        var successes = await processRunStore.GetLatestPerProcessAsync(
            [PipelineCatalog.MatchIngestion.Name, PipelineCatalog.MainAnalysis.Name], onlySuccesses: true, ct);

        var latestMatchIngestionSuccess = successes
            .Where(run => run.ProcessName == PipelineCatalog.MatchIngestion.Name)
            .Select(run => (DateTime?)run.FinishedAtUtc)
            .FirstOrDefault();

        var latestMainAnalysisSuccess = successes
            .Where(run => run.ProcessName == PipelineCatalog.MainAnalysis.Name)
            .Select(run => (DateTime?)run.FinishedAtUtc)
            .FirstOrDefault();

        return new PipelineGapReadModel
        {
            MatchIngestionToMainAnalysisMinutes = ComputeGapMinutes(latestMatchIngestionSuccess, latestMainAnalysisSuccess),
            ChampionDataLagMinutes = ComputeGapMinutes(latestChampionDataSignal, latestScopedRawMatchStartAtUtc)
        };
    }

    /// <summary>
    /// The two tiles read off the data-quality detectors, from one run of them. A failure costs both
    /// their measurement, so both report unknown with the same reason.
    /// </summary>
    private async Task<IReadOnlyList<PipelineHealthSignalReadModel>> SafeDetectorSignalsAsync(
        CancellationToken ct)
    {
        var detectors = await measurements.TryAsync(
            "Pipeline-health data-quality signals", () => dataQualityDetectors.GetDetectorsAsync(ct), ct);
        if (!detectors.IsMeasured)
        {
            return
            [
                UnmeasurableSignal("dataQuality", "Data quality", "/data-quality", detectors.UnknownReason),
                UnmeasurableSignal("ingestionLag", "Ingestion lag & queues", "/data-quality", detectors.UnknownReason)
            ];
        }

        return
        [
            PipelineHealthEvaluator.EvaluateDataQuality(detectors.Value!),
            PipelineHealthEvaluator.EvaluateDetectorAsSignal(
                detectors.Value!,
                detectorKey: "ingestionLag",
                signalKey: "ingestionLag",
                title: "Ingestion lag & queues")
        ];
    }

    /// <summary>
    /// The region-balance panel, degraded to its reason on failure: a broken per-region read costs
    /// that panel, not the cockpit.
    /// </summary>
    private async Task<RegionBalanceReadModel> SafeRegionBalanceAsync(DateTime nowUtc, CancellationToken ct)
    {
        var balance = await measurements.TryAsync(
            "Pipeline-health region balance", () => regionBalance.GetAsync(nowUtc, ct), ct);
        return balance.IsMeasured ? balance.Value! : new RegionBalanceReadModel { UnknownReason = balance.UnknownReason };
    }

    private async Task<PipelineHealthSignalReadModel> SafeSignalAsync(
        string key,
        string title,
        string detailPath,
        Func<Task<PipelineHealthSignalReadModel>> build,
        CancellationToken ct)
    {
        var signal = await measurements.TryAsync($"Pipeline-health signal {key}", build, ct);
        return signal.IsMeasured ? signal.Value! : UnmeasurableSignal(key, title, detailPath, signal.UnknownReason);
    }

    private static PipelineHealthSignalReadModel UnmeasurableSignal(
        string key,
        string title,
        string detailPath,
        string reason)
        => new()
        {
            Key = key,
            Title = title,
            Status = DetectorStatus.Unknown,
            Headline = "This signal could not be measured.",
            UnknownReason = reason,
            DetailPath = detailPath
        };

    private static double? ComputeGapMinutes(DateTime? from, DateTime? to)
    {
        if (from is null || to is null)
        {
            return null;
        }

        return (to.Value - from.Value).TotalMinutes;
    }

    /// <summary>
    /// A process run's error as the cockpit shows it: in full outside production, never in
    /// production, where raw exception text can leak paths, connection-string fragments or type names.
    /// </summary>
    private static string? SanitizeError(string? error, bool sanitize)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return null;
        }

        return sanitize ? Measurements.InternalError : error;
    }
}
