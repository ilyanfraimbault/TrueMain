using Data.Pipeline;
using Microsoft.Extensions.Options;
using Observability.Logging;
using Observability.Ops;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Processes;

namespace TrueMain.Services.Ops.Stats;

/// <summary>
/// Buckets the recorded <c>MatchIngestion</c> run summaries into a throughput series (see
/// <see cref="MatchesIngestedReadModel"/> for why not <c>matches.CreatedAtUtc</c>).
/// <para>
/// The counters are summed in memory: they live inside <c>ProcessRunDocument.SummaryJson</c>,
/// stored as opaque JSON text so the admin receives the recorder's exact bytes, and Mongo cannot
/// sum a field inside a string. Mongo does the indexed range scan, this does the arithmetic.
/// </para>
/// </summary>
public sealed class MatchesIngestedQueryService(
    IProcessRunStore store,
    IOptions<MongoLoggingOptions> mongoOptions,
    TimeProvider timeProvider)
{
    /// <summary>The process whose summaries carry the ingestion counters.</summary>
    private static readonly string ProcessName = PipelineCatalog.MatchIngestion.Name;

    private const int DefaultWindowDays = 30;

    /// <summary>
    /// Upper bound on the requested window: past the run-retention TTL there is nothing to find, and an
    /// unbounded value would only widen the scan.
    /// </summary>
    private const int MaxWindowDays = 365;

    public async Task<MatchesIngestedReadModel> GetAsync(
        IngestionTimeGranularity granularity,
        int? windowDays,
        CancellationToken ct)
    {
        var days = WindowDays.Resolve(windowDays, DefaultWindowDays, MaxWindowDays);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var since = nowUtc.Date.AddDays(-days);

        var retentionDays = (int)Math.Round(mongoOptions.Value.ProcessRunsRetention.TotalDays);

        var runs = await store.GetRunSummariesAsync([ProcessName], since, ct);

        var model = new MatchesIngestedReadModel
        {
            WindowDays = days,
            RetentionDays = retentionDays,
        };

        if (runs.Count == 0)
        {
            return model;
        }

        var totals = new Dictionary<DateTime, Counters>();
        foreach (var run in runs)
        {
            ct.ThrowIfCancellationRequested();

            var bucket = RunTimeBuckets.Truncate(run.StartedAtUtc, granularity);
            var counters = totals.TryGetValue(bucket, out var existing) ? existing : new Counters();

            // A run always counts, summary or not: dropping failed or running passes would make a
            // crash-looping ingestor look idle.
            counters.Runs++;

            if (TryReadCounters(run.SummaryJson, out var inserted, out var skipped, out var timelines))
            {
                counters.Inserted += inserted;
                counters.Skipped += skipped;
                counters.Timelines += timelines;
            }

            totals[bucket] = counters;
        }

        // Zero-fill from the oldest run we have, not the window's edge: an older period was not measured,
        // and zeros there would assert an idle pipeline we have no record of.
        var earliest = runs[0].StartedAtUtc;
        var buckets = new List<MatchesIngestedBucket>();
        var cursor = RunTimeBuckets.Truncate(earliest, granularity);
        var last = RunTimeBuckets.Truncate(nowUtc, granularity);

        while (cursor <= last)
        {
            var counters = totals.TryGetValue(cursor, out var found) ? found : new Counters();
            buckets.Add(new MatchesIngestedBucket(
                RunTimeBuckets.Format(cursor),
                counters.Inserted,
                counters.Skipped,
                counters.Timelines,
                counters.Runs));

            cursor = RunTimeBuckets.Advance(cursor, granularity);
        }

        return model with
        {
            Buckets = buckets,
            EarliestRunAtUtc = earliest,
        };
    }

    /// <summary>
    /// Reads the three counters off the stored summary; false when the run recorded none (a failure,
    /// an abandoned run, or a no-work pass with another shape). The run still counts, its counters
    /// absent rather than assumed zero.
    /// </summary>
    private static bool TryReadCounters(string? summaryJson, out long inserted, out long skipped, out long timelines)
    {
        inserted = 0;
        skipped = 0;
        timelines = 0;

        using var document = ProcessRunSummaryParsing.TryParseObject(summaryJson);
        if (document is null)
        {
            return false;
        }

        inserted = ProcessRunSummaryParsing.ReadInt64(document.RootElement, RunSummaryFields.MatchIngestion.MatchesInserted);
        skipped = ProcessRunSummaryParsing.ReadInt64(document.RootElement, RunSummaryFields.MatchIngestion.MatchesSkipped);
        timelines = ProcessRunSummaryParsing.ReadInt64(document.RootElement, RunSummaryFields.MatchIngestion.TimelinesUpdated);
        return true;
    }

    private struct Counters
    {
        public long Inserted;
        public long Skipped;
        public long Timelines;
        public int Runs;
    }
}
