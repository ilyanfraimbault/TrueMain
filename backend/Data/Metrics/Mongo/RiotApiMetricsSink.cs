using System.Linq.Expressions;
using System.Threading.Channels;
using Data.Logging.Mongo;
using Data.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Data.Metrics.Mongo;

/// <summary>
/// Background service that drains the <see cref="RiotApiMetricsChannel"/> and folds
/// each batch into per-minute <see cref="RiotApiCallRollupDocument"/> rollups in the
/// <c>riot_api_call_rollups</c> collection, one <c>$inc</c>-upsert per
/// <c>(minute, endpoint, statusCode, callerProcess, route)</c> key. Batches by count
/// (<see cref="MongoLoggingOptions.BatchSize"/>) or time
/// (<see cref="MongoLoggingOptions.FlushInterval"/>), whichever comes first.
/// A trimmed-down sibling of <c>MongoLogSink</c> sharing its bounded-channel,
/// graceful-degradation and re-entry-safe shape — but rolling up instead of
/// inserting one document per call, so the collection (and the panel's
/// whole-window aggregations) no longer scale with raw call volume.
/// </summary>
/// <remarks>
/// Like the log sink, this never logs through <c>ILogger</c> on its failure path
/// (it could re-enter the logging Mongo client); failures are reported to
/// <see cref="Console.Error"/> and dropped, so a Mongo outage degrades to "no
/// metrics persisted" rather than crashing the host.
/// </remarks>
internal sealed class RiotApiMetricsSink(
    RiotApiMetricsChannel channel,
    MongoLogContext context,
    IOptions<MongoLoggingOptions> options) : BackgroundService
{
    // Unordered: one failed upsert (e.g. a transient duplicate-key race on insert)
    // must not abort the rest of the batch.
    private static readonly BulkWriteOptions UnorderedBulk = new() { IsOrdered = false };
    private static readonly UpdateDefinitionBuilder<RiotApiCallRollupDocument> Update =
        Builders<RiotApiCallRollupDocument>.Update;
    private readonly MongoLoggingOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // context.IsActive already implies the Mongo store is configured, so this
        // single guard covers the disabled-config and no-connection-string cases.
        if (!context.IsActive)
        {
            return;
        }

        var batchSize = Math.Max(1, _options.BatchSize);
        var reader = channel.Reader;

        // Create the TTL + read indexes once on startup. A failure here must not
        // crash the host; cancellation must still fall through to the final drain
        // so queued records aren't lost.
        try
        {
            await EnsureIndexesAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            await DrainRemainingAsync(reader, batchSize);
            return;
        }
        catch (Exception ex)
        {
            ReportError($"[RiotApiMetricsSink] failed to ensure indexes: {ex}");
        }

        var flushInterval = _options.FlushInterval > TimeSpan.Zero
            ? _options.FlushInterval
            : TimeSpan.FromSeconds(2);
        var buffer = new List<RiotApiCallRecord>(batchSize);

        try
        {
            while (await reader.WaitToReadAsync(stoppingToken))
            {
                using var batchWindow = new CancellationTokenSource(flushInterval);
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                    stoppingToken, batchWindow.Token);

                buffer.Clear();
                buffer.Add(await reader.ReadAsync(stoppingToken));

                try
                {
                    while (buffer.Count < batchSize
                           && await reader.WaitToReadAsync(linked.Token)
                           && reader.TryRead(out var next))
                    {
                        buffer.Add(next);
                    }
                }
                catch (OperationCanceledException) when (batchWindow.IsCancellationRequested
                                                         && !stoppingToken.IsCancellationRequested)
                {
                    // Flush window elapsed; persist whatever we have so far.
                }

                await PersistAsync(buffer, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down; fall through to a best-effort final drain.
        }

        await DrainRemainingAsync(reader, batchSize);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // Stop accepting new records so the drain terminates deterministically.
        channel.Complete();
        await base.StopAsync(cancellationToken);
    }

    private async Task DrainRemainingAsync(ChannelReader<RiotApiCallRecord> reader, int batchSize)
    {
        var buffer = new List<RiotApiCallRecord>(batchSize);
        while (reader.TryRead(out var record))
        {
            buffer.Add(record);
            if (buffer.Count >= batchSize)
            {
                await PersistAsync(buffer, CancellationToken.None);
                buffer.Clear();
            }
        }

        if (buffer.Count > 0)
        {
            await PersistAsync(buffer, CancellationToken.None);
        }
    }

    /// <summary>
    /// Folds the drained <paramref name="records"/> into per-minute rollups and
    /// applies them as one unordered <c>$inc</c>-upsert per
    /// <c>(bucketStartUtc, endpoint, statusCode, callerProcess, route)</c> key. The unique
    /// index on that key (see <see cref="EnsureIndexesAsync"/>)
    /// makes each upsert target exactly one document; the filter supplies the key
    /// fields on insert, so they are not re-set in the update.
    /// </summary>
    private async Task PersistAsync(IReadOnlyList<RiotApiCallRecord> records, CancellationToken ct)
    {
        if (records.Count == 0)
        {
            return;
        }

        // Fold always yields at least one write here: records is non-empty (guarded
        // above) and every record maps to an accumulator, every accumulator to a write.
        var rollups = Fold(records);

        try
        {
            await context.RiotApiCallRollups.BulkWriteAsync(rollups, UnorderedBulk, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutdown raced the flush; drop this batch rather than blocking exit.
        }
        catch (MongoBulkWriteException<RiotApiCallRollupDocument> ex)
        {
            // Unordered bulk: the successful upserts are already persisted, so report
            // only the count that actually failed (e.g. a duplicate-key collision)
            // rather than the whole batch size.
            ReportError($"[RiotApiMetricsSink] failed to persist {ex.WriteErrors.Count}/{rollups.Count} rollup(s): {ex.Message}");
        }
        catch (Exception ex)
        {
            ReportError($"[RiotApiMetricsSink] failed to persist {rollups.Count} rollup(s): {ex}");
        }
    }

    /// <summary>
    /// Groups a batch by <c>(minute, endpoint, statusCode, callerProcess, route)</c> and
    /// builds one upsert per group: <c>$inc</c> the count and latency sum, <c>$max</c>
    /// the last-called timestamp, and <c>$set</c> the last-seen descriptive/rate-limit
    /// fields.
    /// </summary>
    /// <remarks>
    /// Only <em>non-null</em> field values are <c>$set</c>: a later call in the same
    /// minute whose Riot response omitted a header (e.g. a 429 with no
    /// <c>Retry-After</c>) must not erase a value an earlier call stored — a
    /// <c>$set: null</c> would overwrite it unconditionally. The accumulator keeps
    /// the last-seen non-null value per field; because the channel drains in FIFO
    /// (roughly timestamp) order, that is the freshest value in the bucket.
    /// </remarks>
    private List<WriteModel<RiotApiCallRollupDocument>> Fold(IReadOnlyList<RiotApiCallRecord> records)
    {
        // Route is part of the key (#1458): Riot enforces the app limit per routing host, and
        // match-v5 runs on three of them at once, so a route kept as "last seen in the bucket"
        // would hand one host's calls to another and make per-host utilisation unreadable.
        var accumulators = new Dictionary<(DateTime Bucket, string Endpoint, int StatusCode, string? CallerProcess, string? Route), Accumulator>();

        foreach (var record in records)
        {
            var bucket = new DateTime(
                record.TimestampUtc.Year, record.TimestampUtc.Month, record.TimestampUtc.Day,
                record.TimestampUtc.Hour, record.TimestampUtc.Minute, 0, DateTimeKind.Utc);
            var endpoint = StoredText.Truncate(record.Endpoint, 128) ?? string.Empty;
            var callerProcess = StoredText.Truncate(record.CallerProcess, 64);
            var route = StoredText.Truncate(record.Route, 32);
            var key = (bucket, endpoint, record.StatusCode, callerProcess, route);

            if (!accumulators.TryGetValue(key, out var acc))
            {
                acc = new Accumulator();
                accumulators[key] = acc;
            }

            acc.Add(record);
        }

        var writes = new List<WriteModel<RiotApiCallRollupDocument>>(accumulators.Count);
        foreach (var ((bucket, endpoint, statusCode, callerProcess, route), acc) in accumulators)
        {
            var filter = Builders<RiotApiCallRollupDocument>.Filter.And(
                Builders<RiotApiCallRollupDocument>.Filter.Eq(doc => doc.BucketStartUtc, bucket),
                Builders<RiotApiCallRollupDocument>.Filter.Eq(doc => doc.Endpoint, endpoint),
                Builders<RiotApiCallRollupDocument>.Filter.Eq(doc => doc.StatusCode, statusCode),
                Builders<RiotApiCallRollupDocument>.Filter.Eq(doc => doc.CallerProcess, callerProcess),
                Builders<RiotApiCallRollupDocument>.Filter.Eq(doc => doc.Route, route));

            // Key fields (bucket/endpoint/statusCode/callerProcess/route) come from the
            // filter on insert, so they are intentionally not in the update —
            // setting them too would conflict with the filter-implied values.
            var updates = new List<UpdateDefinition<RiotApiCallRollupDocument>>
            {
                Update.Inc(doc => doc.Count, acc.Count),
                Update.Inc(doc => doc.SumLatencyMs, acc.SumLatencyMs),
                Update.Max(doc => doc.LastCalledAtUtc, acc.LastCalledAtUtc),
                // On insert only: a pre-#1458 document matched in the deploy minute keeps
                // its legacy status rather than being certified per-route.
                Update.SetOnInsert(doc => doc.RouteKeyed, true)
            };

            // Last-seen non-null wins; a null is skipped so it never clobbers a
            // value an earlier flush persisted for the same bucket.
            SetIfPresent(updates, doc => doc.Method, StoredText.Truncate(acc.Method, 16));
            SetIfPresent(updates, doc => doc.AppRateLimit, StoredText.Truncate(acc.AppRateLimit, 128));
            SetIfPresent(updates, doc => doc.AppRateLimitCount, StoredText.Truncate(acc.AppRateLimitCount, 128));
            SetIfPresent(updates, doc => doc.MethodRateLimit, StoredText.Truncate(acc.MethodRateLimit, 128));
            SetIfPresent(updates, doc => doc.MethodRateLimitCount, StoredText.Truncate(acc.MethodRateLimitCount, 128));
            SetIfPresent(updates, doc => doc.RateLimitType, StoredText.Truncate(acc.RateLimitType, 32));
            // Host-level tag, stamped from config rather than carried per record.
            SetIfPresent(updates, doc => doc.ProcessName, StoredText.Truncate(_options.ProcessName, 64));
            if (acc.RetryAfterSeconds is int retryAfter)
            {
                updates.Add(Update.Set(doc => doc.RetryAfterSeconds, retryAfter));
            }

            writes.Add(new UpdateOneModel<RiotApiCallRollupDocument>(filter, Update.Combine(updates))
            {
                IsUpsert = true
            });
        }

        return writes;
    }

    private static void SetIfPresent(
        List<UpdateDefinition<RiotApiCallRollupDocument>> updates,
        Expression<Func<RiotApiCallRollupDocument, string?>> field,
        string? value)
    {
        if (value is not null)
        {
            updates.Add(Update.Set(field, value));
        }
    }

    /// <summary>
    /// In-memory fold state for one rollup key group:
    /// running count and latency sum, the max timestamp, and the last-seen non-null
    /// value of each descriptive/rate-limit field.
    /// </summary>
    private sealed class Accumulator
    {
        public long Count { get; private set; }
        public long SumLatencyMs { get; private set; }
        public DateTime LastCalledAtUtc { get; private set; }
        public string? Method { get; private set; }
        public string? AppRateLimit { get; private set; }
        public string? AppRateLimitCount { get; private set; }
        public string? MethodRateLimit { get; private set; }
        public string? MethodRateLimitCount { get; private set; }
        public int? RetryAfterSeconds { get; private set; }
        public string? RateLimitType { get; private set; }

        public void Add(RiotApiCallRecord record)
        {
            Count++;
            SumLatencyMs += record.LatencyMs;
            if (record.TimestampUtc >= LastCalledAtUtc)
            {
                LastCalledAtUtc = record.TimestampUtc;
            }

            // Coalesce: keep the last non-null value seen for each field so a header
            // a call omitted doesn't drop one an earlier call in the batch provided.
            // Method is non-nullable on the record, so coalesce on emptiness instead.
            Method = record.Method.Length > 0 ? record.Method : Method;
            AppRateLimit = record.AppRateLimit ?? AppRateLimit;
            AppRateLimitCount = record.AppRateLimitCount ?? AppRateLimitCount;
            MethodRateLimit = record.MethodRateLimit ?? MethodRateLimit;
            MethodRateLimitCount = record.MethodRateLimitCount ?? MethodRateLimitCount;
            RetryAfterSeconds = record.RetryAfterSeconds ?? RetryAfterSeconds;
            RateLimitType = record.RateLimitType ?? RateLimitType;
        }
    }

    private static void ReportError(string message)
    {
        try
        {
            Console.Error.WriteLine(message);
        }
        catch
        {
            // Nothing safe left to do.
        }
    }

    /// <summary>
    /// Creates the supporting indexes for the <c>riot_api_call_rollups</c> metrics
    /// collection idempotently (#93): a unique <c>(bucketStartUtc, endpoint,
    /// statusCode, callerProcess, route)</c> compound so each <c>$inc</c>-upsert targets
    /// exactly one rollup, a descending <c>bucketStartUtc</c> index for window
    /// scans, an <c>(endpoint, bucketStartUtc)</c> compound for the per-endpoint
    /// filter, and the reconciled TTL index on <c>bucketStartUtc</c> enforcing
    /// <see cref="MongoLoggingOptions.RiotApiCallsRetention"/>. Called once on
    /// <c>RiotApiMetricsSink</c> startup; safe to re-run.
    /// </summary>
    private async Task EnsureIndexesAsync(CancellationToken ct)
    {
        await MongoLegacyCleanup.RetireRiotApiCallRollupKeysAsync(context.RiotApiCallRollups, ct);

        var models = new List<CreateIndexModel<RiotApiCallRollupDocument>>
        {
            // The upsert key: one rollup per minute/endpoint/status/caller/route. Unique
            // so a concurrency race can't split a bucket into duplicate documents.
            new(Builders<RiotApiCallRollupDocument>.IndexKeys
                    .Ascending(doc => doc.BucketStartUtc).Ascending(doc => doc.Endpoint)
                    .Ascending(doc => doc.StatusCode).Ascending(doc => doc.CallerProcess)
                    .Ascending(doc => doc.Route),
                new CreateIndexOptions { Name = "ux_bucket_endpoint_status_caller_route", Unique = true }),
            // The window lower bound (bucketStartUtc >= since) is on every read; a
            // descending index serves it and the newest-first rate-limit lookup.
            new(Builders<RiotApiCallRollupDocument>.IndexKeys.Descending(doc => doc.BucketStartUtc),
                new CreateIndexOptions { Name = "ix_timestamp_desc" }),
            // Back the optional endpoint filter: scan one endpoint within a window.
            new(Builders<RiotApiCallRollupDocument>.IndexKeys
                    .Ascending(doc => doc.Endpoint)
                    .Descending(doc => doc.BucketStartUtc),
                new CreateIndexOptions { Name = "ix_endpoint_timestamp" })
        };

        await context.RiotApiCallRollups.Indexes.CreateManyAsync(models, ct);

        await MongoIndexes.ReconcileTtlAsync(
            context.RiotApiCallRollups, doc => doc.BucketStartUtc, context.Options.RiotApiCallsRetention, ct);
    }
}
