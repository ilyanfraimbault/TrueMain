using System.Text.Json;
using Data.Pipeline;
using Microsoft.Extensions.Options;
using Observability.Logging;
using Observability.Ops;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Processes;

namespace TrueMain.Services.Ops.Candidates;

/// <summary>
/// Buckets the run summaries of the processes that move a candidate into one funnel series (see
/// <see cref="CandidateFunnelReadModel"/> for why run summaries rather than row counts).
/// </summary>
/// <remarks>
/// One store call covers them all: the summaries are opaque JSON text Mongo cannot sum inside, so
/// the server does the indexed <c>(processName, startedAtUtc)</c> scan and this does the parsing
/// and arithmetic.
/// </remarks>
public sealed class CandidateFunnelQueryService(
    IProcessRunStore store,
    IOptions<MongoLoggingOptions> mongoOptions,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Every process that moves a candidate between statuses. <c>MatchDataRetention</c> is absent: it
    /// deletes stale candidates rather than advancing them, so its count belongs to the retention
    /// panel.
    /// </summary>
    private static readonly string[] ContributingProcesses =
        [
            PipelineCatalog.Discovery.Name,
            PipelineCatalog.Harvest.Name,
            PipelineCatalog.ManualSeed.Name,
            PipelineCatalog.Scoring.Name,
            PipelineCatalog.MatchIngestion.Name,
            PipelineCatalog.MainAnalysis.Name
        ];

    /// <summary>
    /// The forward-only counter. Its presence is the signal: a run recorded before it existed has no
    /// such key, and reading that as zero would claim a stall the pipeline never had.
    /// </summary>
    private const string ValidatedCounter = RunSummaryFields.MatchIngestion.AccountsValidated;

    private const int DefaultWindowDays = 30;

    /// <summary>
    /// Upper bound on the requested window. Beyond the run-retention TTL there is
    /// nothing to find anyway, and an unbounded value would only widen the scan.
    /// </summary>
    private const int MaxWindowDays = 365;

    public async Task<CandidateFunnelReadModel> GetAsync(
        IngestionTimeGranularity granularity,
        int? windowDays,
        CancellationToken ct)
    {
        var days = WindowDays.Resolve(windowDays, DefaultWindowDays, MaxWindowDays);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var since = nowUtc.Date.AddDays(-days);

        var retentionDays = (int)Math.Round(mongoOptions.Value.ProcessRunsRetention.TotalDays);

        var runs = await store.GetRunSummariesAsync(ContributingProcesses, since, ct);

        var model = new CandidateFunnelReadModel
        {
            WindowDays = days,
            RetentionDays = retentionDays,
        };

        if (runs.Count == 0)
        {
            return model;
        }

        var totals = new Dictionary<DateTime, Counters>();
        DateTime? validatedFirstMeasuredAt = null;

        foreach (var run in runs)
        {
            ct.ThrowIfCancellationRequested();

            var bucket = RunTimeBuckets.Truncate(run.StartedAtUtc, granularity);
            var counters = totals.TryGetValue(bucket, out var existing) ? existing : new Counters();

            // A run always counts, summary or not: dropping failed or running passes would make a
            // crash-looping pipeline look idle.
            counters.Runs++;

            using (var document = ProcessRunSummaryParsing.TryParseObject(run.SummaryJson))
            {
                if (document is not null)
                {
                    Accumulate(ref counters, run.ProcessName, document.RootElement, run.StartedAtUtc, ref validatedFirstMeasuredAt);
                }
            }

            totals[bucket] = counters;
        }

        // Zero-fill from the oldest run we have, never the window's edge: older periods were not measured,
        // and zeros would assert an idle pipeline we have no record of.
        var earliest = runs[0].StartedAtUtc;
        var validatedFrom = validatedFirstMeasuredAt is { } measuredAt
            ? RunTimeBuckets.Truncate(measuredAt, granularity)
            : (DateTime?)null;

        var buckets = new List<CandidateFunnelBucket>();
        var cursor = RunTimeBuckets.Truncate(earliest, granularity);
        var last = RunTimeBuckets.Truncate(nowUtc, granularity);

        while (cursor <= last)
        {
            var counters = totals.TryGetValue(cursor, out var found) ? found : new Counters();

            // Zero once the counter existed, absent before: past that boundary a quiet period really
            // validated nothing.
            var validated = validatedFrom is { } from && cursor >= from ? counters.Validated : (long?)null;

            buckets.Add(new CandidateFunnelBucket(
                RunTimeBuckets.Format(cursor),
                counters.IntakeLadder,
                counters.IntakeHarvest,
                counters.IntakeManual,
                counters.Scored,
                counters.Promoted,
                validated,
                counters.Demoted,
                counters.Runs));

            cursor = RunTimeBuckets.Advance(cursor, granularity);
        }

        return model with
        {
            Buckets = buckets,
            EarliestRunAtUtc = earliest,
            ValidatedFirstMeasuredAtUtc = validatedFirstMeasuredAt,
        };
    }

    /// <summary>
    /// Folds one run's summary into its period. A summary of an unexpected shape contributes nothing:
    /// every read is key-based and absent keys read as 0.
    /// </summary>
    private static void Accumulate(
        ref Counters counters,
        string processName,
        JsonElement summary,
        DateTime startedAtUtc,
        ref DateTime? validatedFirstMeasuredAt)
    {
        switch (PipelineCatalog.Find(processName)?.Mode)
        {
            case JobMode.DiscoveryOnly:
                counters.IntakeLadder += SumOverPlatforms(summary, RunSummaryFields.Discovery.Platforms, RunSummaryFields.Discovery.CandidatesInserted);
                break;

            case JobMode.HarvestOnly:
                counters.IntakeHarvest += ProcessRunSummaryParsing.ReadInt64(summary, RunSummaryFields.Harvest.CandidatesInserted);
                break;

            case JobMode.ManualSeedOnly:
                counters.IntakeManual += ProcessRunSummaryParsing.ReadInt64(summary, RunSummaryFields.ManualSeed.CandidatesQueued);
                break;

            case JobMode.ScoringOnly:
                counters.Scored += SumOverPlatforms(summary, RunSummaryFields.Scoring.Platforms, RunSummaryFields.Scoring.Scored);
                counters.Promoted += SumOverPlatforms(summary, RunSummaryFields.Scoring.Platforms, RunSummaryFields.Scoring.Queued);
                break;

            case JobMode.MatchIngestionOnly:
                if (summary.TryGetProperty(ValidatedCounter, out var validated)
                    && validated.ValueKind == JsonValueKind.Number
                    && validated.TryGetInt64(out var validatedCount))
                {
                    counters.Validated += validatedCount;

                    // Runs arrive oldest first, so the first carrying the key starts the validated series.
                    validatedFirstMeasuredAt ??= startedAtUtc;
                }

                break;

            case JobMode.MainAnalysisOnly:
                counters.Demoted += ProcessRunSummaryParsing.ReadInt64(summary, RunSummaryFields.MainAnalysis.DemotedAccounts);
                break;
        }
    }

    /// <summary>
    /// Sums a counter across the per-platform breakdown. Discovery and Scoring have no run-level
    /// total, so the platform array is the number; an absent <c>platforms</c> sums to 0.
    /// </summary>
    private static long SumOverPlatforms(JsonElement summary, string platformsKey, string property)
    {
        if (!summary.TryGetProperty(platformsKey, out var platforms)
            || platforms.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        var total = 0L;
        foreach (var platform in platforms.EnumerateArray())
        {
            if (platform.ValueKind == JsonValueKind.Object)
            {
                total += ProcessRunSummaryParsing.ReadInt64(platform, property);
            }
        }

        return total;
    }

    private struct Counters
    {
        public long IntakeLadder;
        public long IntakeHarvest;
        public long IntakeManual;
        public long Scored;
        public long Promoted;
        public long Validated;
        public long Demoted;
        public int Runs;
    }
}
