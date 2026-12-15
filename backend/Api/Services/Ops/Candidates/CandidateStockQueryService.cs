using Data.Entities;
using Microsoft.Extensions.Options;
using Observability.Logging;
using Observability.Metrics;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Database;
using TrueMain.Services.Ops.Processes;

namespace TrueMain.Services.Ops.Candidates;

/// <summary>
/// Shapes the hourly candidate-stock snapshots into the admin panel's level series. A thin adapter
/// like <see cref="DbStorageHistoryQueryService"/>: the store owns the query, this owns the
/// arithmetic, which for a stock means picking the right reading, not adding readings up.
/// </summary>
public sealed class CandidateStockQueryService(
    ICandidateStockSnapshotStore store,
    IOptions<MongoLoggingOptions> mongoOptions,
    TimeProvider timeProvider)
{
    private const int DefaultWindowDays = 7;

    /// <summary>
    /// Upper bound on the requested window: past the snapshot TTL there is nothing to find, and an
    /// unbounded value would only widen the scan.
    /// </summary>
    private const int MaxWindowDays = 365;

    public async Task<CandidateStockReadModel> GetAsync(
        IngestionTimeGranularity granularity,
        int? windowDays,
        CancellationToken ct)
    {
        var days = WindowDays.Resolve(windowDays, DefaultWindowDays, MaxWindowDays);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var since = nowUtc.Date.AddDays(-days);

        var model = new CandidateStockReadModel
        {
            WindowDays = days,
            RetentionDays = (int)Math.Round(mongoOptions.Value.CandidateStockSnapshotsRetention.TotalDays),
        };

        var points = await store.GetHistoryAsync(since, ct);
        if (points.Count == 0)
        {
            // No snapshots yet (the step has not run, or Mongo is unconfigured): the panel says "no history yet".
            return model;
        }

        // Two nested reductions, in this order and not the other:
        //   1. per hour, sum the platforms — disjoint populations at one instant;
        //   2. per bucket, keep the LAST hour — a level is sampled, never accumulated.
        // Doing it the other way (sum the buckets, then pick a platform) would report a
        // day of hourly readings as a level twenty-four times too high.
        var hourly = new SortedDictionary<DateTime, HourReading>();
        foreach (var point in points)
        {
            ct.ThrowIfCancellationRequested();

            // A status this build does not know (a future one, or the removed Rejected, whose snapshots only
            // ever recorded 0): skip it rather than folding it into another bucket.
            if (!Enum.TryParse<MainCandidateStatus>(point.Status, ignoreCase: false, out var status))
            {
                continue;
            }

            if (!hourly.TryGetValue(point.SnapshotHourUtc, out var reading))
            {
                reading = new HourReading();
                hourly[point.SnapshotHourUtc] = reading;
            }

            reading.Add(status, point.Count, point.Accounts);
        }

        if (hourly.Count == 0)
        {
            return model;
        }

        // The last hour of each bucket wins: iterating forward, a later hour overwrites the entry.
        var buckets = new SortedDictionary<DateTime, (DateTime SampledAt, HourReading Reading)>();
        foreach (var (hour, reading) in hourly)
        {
            buckets[RunTimeBuckets.Truncate(hour, granularity)] = (hour, reading);
        }

        // No zero-fill between buckets: a gap means the ingestor was not running, and a zero would claim
        // the funnel emptied out. The chart breaks the line instead.
        return model with
        {
            Buckets = [.. buckets.Select(entry => new CandidateStockBucket(
                RunTimeBuckets.Format(entry.Key),
                entry.Value.Reading.Rows.GetValueOrDefault(MainCandidateStatus.New),
                entry.Value.Reading.Rows.GetValueOrDefault(MainCandidateStatus.Scored),
                entry.Value.Reading.Rows.GetValueOrDefault(MainCandidateStatus.Queued),
                entry.Value.Reading.Rows.GetValueOrDefault(MainCandidateStatus.Processing),
                entry.Value.Reading.Rows.GetValueOrDefault(MainCandidateStatus.Validated),
                entry.Value.SampledAt,
                entry.Value.Reading.ToAccounts()))],
            EarliestSnapshotAtUtc = hourly.Keys.First(),
            LatestSnapshotAtUtc = hourly.Keys.Last(),
        };
    }

    /// <summary>
    /// One hour's reading summed across platforms, in both units. Platforms are disjoint, so the
    /// per-platform distinct accounts sum like the rows. All-or-nothing: an hour where any platform's
    /// document predates the field reports no accounts rather than a sum missing a region.
    /// </summary>
    private sealed class HourReading
    {
        private readonly Dictionary<MainCandidateStatus, long> _accounts = [];
        private bool _accountsComplete = true;

        public Dictionary<MainCandidateStatus, long> Rows { get; } = [];

        public void Add(MainCandidateStatus status, long count, long? accounts)
        {
            Rows[status] = Rows.GetValueOrDefault(status) + count;
            if (accounts is { } value)
            {
                _accounts[status] = _accounts.GetValueOrDefault(status) + value;
            }
            else
            {
                _accountsComplete = false;
            }
        }

        public CandidateStockAccounts? ToAccounts()
            => _accountsComplete
                ? new CandidateStockAccounts(
                    _accounts.GetValueOrDefault(MainCandidateStatus.New),
                    _accounts.GetValueOrDefault(MainCandidateStatus.Scored),
                    _accounts.GetValueOrDefault(MainCandidateStatus.Queued),
                    _accounts.GetValueOrDefault(MainCandidateStatus.Processing),
                    _accounts.GetValueOrDefault(MainCandidateStatus.Validated))
                : null;
    }
}
