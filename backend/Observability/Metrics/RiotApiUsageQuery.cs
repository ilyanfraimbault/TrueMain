using MongoDB.Bson;
using MongoDB.Driver;
using Observability.Logging;

namespace Observability.Metrics;

/// <summary>
/// Read query over <c>riot_api_call_rollups</c> backing the admin <c>/ops/riot-usage</c> panel, on the
/// shared <see cref="MongoLogContext"/> client. Each document already aggregates a minute of calls, so
/// the group stages sum <c>count</c>/<c>sumLatencyMs</c> instead of counting documents.
/// </summary>
public sealed class RiotApiUsageQuery(MongoLogContext context)
{
    private static readonly FilterDefinitionBuilder<RiotApiCallRollupDocument> Filter =
        Builders<RiotApiCallRollupDocument>.Filter;

    // Errored-call count of a rollup: 0 for a success (200 <= statusCode < 400), else the rollup's count
    // (transport faults (0), 429 and 5xx all count). Shared by every group stage so breakdowns agree.
    private static readonly BsonDocument ErrorCount = new("$cond", new BsonArray
    {
        new BsonDocument("$and", new BsonArray
        {
            new BsonDocument("$gte", new BsonArray { "$statusCode", 200 }),
            new BsonDocument("$lt", new BsonArray { "$statusCode", 400 })
        }),
        0,
        "$count"
    });

    // Retry count of a rollup: its count when the status is 429 (a call that spent budget for no data),
    // else 0.
    private static readonly BsonDocument RetryCount = new("$cond", new BsonArray
    {
        new BsonDocument("$eq", new BsonArray { "$statusCode", 429 }),
        "$count",
        0
    });

    /// <summary>
    /// Aggregates Riot API call metrics over the given <paramref name="window"/>:
    /// totals, a per-endpoint breakdown, a status-code breakdown, a bucketed
    /// time-series, and the most recent rate-limit header snapshot.
    /// </summary>
    /// <remarks>
    /// The per-endpoint breakdown is unbounded by design but bounded in practice:
    /// keys come from <c>RiotEndpointClassifier</c>, a fixed finite set, and every
    /// unrecognised path collapses to the single <c>"unknown"</c> key — so the
    /// group never grows with traffic and needs no <c>$limit</c>.
    /// <para>
    /// The rate-limit snapshot is <em>window-scoped only</em>: <paramref name="endpoint"/>
    /// restricts the breakdowns but not the snapshot, because
    /// <c>X-App-Rate-Limit[-Count]</c> is app-wide rather than per endpoint.
    /// </para>
    /// </remarks>
    /// <param name="window">Relative window (also fixes the bucket size).</param>
    /// <param name="endpoint">Optional exact endpoint key to restrict the breakdowns to.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<RiotApiUsage> GetAsync(
        RiotUsageWindow window,
        string? endpoint,
        CancellationToken ct)
    {
        var (since, unit, binSize) = ResolveWindow(window);

        if (!context.IsActive)
        {
            return new RiotApiUsage(since, 0, 0, 0, [], [], [], null, []);
        }

        var normalizedEndpoint = string.IsNullOrWhiteSpace(endpoint) ? null : endpoint.Trim();
        var windowFilter = Filter.Gte(doc => doc.BucketStartUtc, since);
        var filter = windowFilter;
        if (normalizedEndpoint is not null)
        {
            filter &= Filter.Eq(doc => doc.Endpoint, normalizedEndpoint);
        }

        // The six reads are independent: run them concurrently (the driver is thread-safe and pools
        // connections), so the panel waits for the slowest aggregation, not their sum.
        var endpointsTask = AggregateEndpointsAsync(filter, ct);
        var statusCodesTask = AggregateStatusCodesAsync(filter, ct);
        var timeSeriesTask = AggregateTimeSeriesAsync(filter, unit, binSize, ct);
        var callerBreakdownTask = AggregateByCallerAsync(filter, ct);
        var methodLimitsTask = AggregateLatestMethodLimitsAsync(filter, ct);
        // The rate-limit snapshot uses the window-only filter, not the endpoint filter: X-App-Rate-Limit[-Count]
        // is app-wide, so the freshest snapshot reflects current app consumption whatever endpoint is inspected.
        var rateLimitTask = LatestRateLimitAsync(windowFilter, ct);

        await Task.WhenAll(endpointsTask, statusCodesTask, timeSeriesTask, callerBreakdownTask, methodLimitsTask, rateLimitTask);

        var rawEndpoints = await endpointsTask;
        var statusCodes = await statusCodesTask;
        var timeSeries = await timeSeriesTask;
        var callerBreakdown = await callerBreakdownTask;
        var methodLimits = await methodLimitsTask;
        var rateLimit = await rateLimitTask;

        // Merge the separately-aggregated latest method-limit headers onto each
        // endpoint row (see AggregateLatestMethodLimitsAsync for why it's a
        // separate pipeline rather than folded into AggregateEndpointsAsync).
        var endpoints = rawEndpoints
            .Select(e => methodLimits.TryGetValue(e.Endpoint, out var limits)
                ? e with { MethodRateLimit = limits.Limit, MethodRateLimitCount = limits.Count }
                : e)
            .ToList();

        // Totals derive from the per-endpoint rollup so the collection is grouped once. The mean uses the
        // unrounded latency sums (Σ sum / Σ calls), not a re-weighting of per-endpoint averages.
        var totalCalls = endpoints.Sum(e => e.Calls);
        var totalErrors = endpoints.Sum(e => e.Errors);
        var totalLatency = endpoints.Sum(e => e.SumLatencyMs);
        var avgLatency = totalCalls > 0 ? (double)totalLatency / totalCalls : 0;

        return new RiotApiUsage(
            since,
            totalCalls,
            totalErrors,
            avgLatency,
            endpoints,
            statusCodes,
            timeSeries,
            rateLimit,
            callerBreakdown);
    }

    private async Task<IReadOnlyList<RiotApiEndpointUsage>> AggregateEndpointsAsync(
        FilterDefinition<RiotApiCallRollupDocument> filter,
        CancellationToken ct)
    {
        var group = new BsonDocument
        {
            { "_id", "$endpoint" },
            { "calls", new BsonDocument("$sum", "$count") },
            { "errors", new BsonDocument("$sum", ErrorCount) },
            { "sumLatency", new BsonDocument("$sum", "$sumLatencyMs") },
            { "lastCalledAtUtc", new BsonDocument("$max", "$lastCalledAtUtc") }
        };

        var rows = await context.RiotApiCallRollups
            .Aggregate()
            .Match(filter)
            .Group<BsonDocument>(group)
            .Sort(new BsonDocument("calls", -1))
            .ToListAsync(ct);

        return rows.Select(row =>
        {
            var calls = row["calls"].ToInt64();
            var errors = row["errors"].ToInt64();
            var sumLatency = row["sumLatency"].ToInt64();
            return new RiotApiEndpointUsage(
                row["_id"].IsBsonNull ? string.Empty : row["_id"].AsString,
                calls,
                calls - errors,
                errors,
                calls > 0 ? (double)sumLatency / calls : 0,
                sumLatency,
                row["lastCalledAtUtc"].ToUniversalTime(),
                MethodRateLimit: null,
                MethodRateLimitCount: null);
        }).ToList();
    }

    /// <summary>
    /// Latest <c>X-Method-Rate-Limit[-Count]</c> headers per endpoint in the window, merged onto the
    /// endpoint rows by <see cref="GetAsync"/>. Separate from <see cref="AggregateEndpointsAsync"/> rather
    /// than a <c>$first</c> there: that group's sums must stay order-independent, and a freshest minute
    /// without the headers would shadow an earlier real value. Filtering to
    /// <c>methodRateLimitCount != null</c> and sorting descending makes <c>$first</c> the freshest rollup
    /// that carried them.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, (string? Limit, string? Count)>> AggregateLatestMethodLimitsAsync(
        FilterDefinition<RiotApiCallRollupDocument> filter,
        CancellationToken ct)
    {
        var withHeaders = filter & Filter.Ne(doc => doc.MethodRateLimitCount, (string?)null);

        var group = new BsonDocument
        {
            { "_id", "$endpoint" },
            { "methodRateLimit", new BsonDocument("$first", "$methodRateLimit") },
            { "methodRateLimitCount", new BsonDocument("$first", "$methodRateLimitCount") }
        };

        var rows = await context.RiotApiCallRollups
            .Aggregate()
            .Match(withHeaders)
            .Sort(new BsonDocument("bucketStartUtc", -1))
            .Group<BsonDocument>(group)
            .ToListAsync(ct);

        return rows.ToDictionary(
            row => row["_id"].IsBsonNull ? string.Empty : row["_id"].AsString,
            row => (
                row["methodRateLimit"].IsBsonNull ? null : row["methodRateLimit"].AsString,
                row["methodRateLimitCount"].IsBsonNull ? null : row["methodRateLimitCount"].AsString));
    }

    /// <summary>
    /// Calls attributed to each caller process in the window. <c>callerProcess</c> is null for calls
    /// outside a tracked pipeline pass or recorded before attribution existed; those collapse into one
    /// <c>"unknown"</c> row rather than being dropped.
    /// </summary>
    private async Task<IReadOnlyList<RiotApiCallerUsage>> AggregateByCallerAsync(
        FilterDefinition<RiotApiCallRollupDocument> filter,
        CancellationToken ct)
    {
        var group = new BsonDocument
        {
            { "_id", "$callerProcess" },
            { "calls", new BsonDocument("$sum", "$count") },
            { "errors", new BsonDocument("$sum", ErrorCount) }
        };

        var rows = await context.RiotApiCallRollups
            .Aggregate()
            .Match(filter)
            .Group<BsonDocument>(group)
            .Sort(new BsonDocument("calls", -1))
            .ToListAsync(ct);

        return rows
            .Select(row => new RiotApiCallerUsage(
                row["_id"].IsBsonNull ? "unknown" : row["_id"].AsString,
                row["calls"].ToInt64(),
                row["errors"].ToInt64()))
            .ToList();
    }

    private async Task<IReadOnlyList<RiotApiStatusCount>> AggregateStatusCodesAsync(
        FilterDefinition<RiotApiCallRollupDocument> filter,
        CancellationToken ct)
    {
        var group = new BsonDocument
        {
            { "_id", "$statusCode" },
            { "count", new BsonDocument("$sum", "$count") }
        };

        var rows = await context.RiotApiCallRollups
            .Aggregate()
            .Match(filter)
            .Group<BsonDocument>(group)
            .Sort(new BsonDocument("_id", 1))
            .ToListAsync(ct);

        return rows
            .Select(row => new RiotApiStatusCount(row["_id"].ToInt32(), row["count"].ToInt64()))
            .ToList();
    }

    private async Task<IReadOnlyList<RiotApiUsageBucket>> AggregateTimeSeriesAsync(
        FilterDefinition<RiotApiCallRollupDocument> filter,
        string unit,
        int binSize,
        CancellationToken ct)
    {
        // $dateTrunc (Mongo 5.0+) snaps each minute-rollup to the display bucket boundary. The display bins
        // are multiples of the 1-minute rollup granularity, so re-bucketing is exact.
        var bucket = new BsonDocument("$dateTrunc", new BsonDocument
        {
            { "date", "$bucketStartUtc" },
            { "unit", unit },
            { "binSize", binSize }
        });

        var group = new BsonDocument
        {
            { "_id", bucket },
            { "calls", new BsonDocument("$sum", "$count") },
            { "errors", new BsonDocument("$sum", ErrorCount) },
            { "retries", new BsonDocument("$sum", RetryCount) }
        };

        var rows = await context.RiotApiCallRollups
            .Aggregate()
            .Match(filter)
            .Group<BsonDocument>(group)
            .Sort(new BsonDocument("_id", 1))
            .ToListAsync(ct);

        return rows
            .Select(row => new RiotApiUsageBucket(
                row["_id"].ToUniversalTime(),
                row["calls"].ToInt64(),
                row["errors"].ToInt64(),
                row["retries"].ToInt64()))
            .ToList();
    }

    private async Task<RiotApiRateLimitSnapshot?> LatestRateLimitAsync(
        FilterDefinition<RiotApiCallRollupDocument> filter,
        CancellationToken ct)
    {
        // The app rate-limit count is on (almost) every Riot response, so the newest rollup carries the
        // current consumption. $ne null (not $exists) so a present-but-null field never masks an older value.
        var withHeaders = filter & Filter.Ne(doc => doc.AppRateLimitCount, (string?)null);

        // Sort on BucketStartUtc (not LastCalledAtUtc) so the ix_timestamp_desc index serves both filter and
        // sort. The two are always in the same minute, so the skew is immaterial; ObservedAtUtc still reports
        // the precise last-call time.
        var doc = await context.RiotApiCallRollups
            .Find(withHeaders)
            .Sort(Builders<RiotApiCallRollupDocument>.Sort.Descending(d => d.BucketStartUtc))
            .Limit(1)
            .FirstOrDefaultAsync(ct);

        if (doc is null)
        {
            return null;
        }

        return new RiotApiRateLimitSnapshot(
            doc.LastCalledAtUtc,
            doc.AppRateLimit,
            doc.AppRateLimitCount,
            doc.MethodRateLimit,
            doc.MethodRateLimitCount,
            doc.RetryAfterSeconds,
            doc.RateLimitType);
    }

    /// <summary>
    /// The lower time bound and display bin of <paramref name="window"/>. Shared with
    /// <see cref="RiotQuotaQuery"/> so both panels read exactly the same span.
    /// </summary>
    internal static (DateTime Since, string Unit, int BinSize) ResolveWindow(RiotUsageWindow window)
    {
        var now = DateTime.UtcNow;
        return window switch
        {
            RiotUsageWindow.LastHour => (now.AddHours(-1), "minute", 5),
            RiotUsageWindow.Last7Days => (now.AddDays(-7), "hour", 6),
            RiotUsageWindow.Last30Days => (now.AddDays(-30), "day", 1),
            _ => (now.AddHours(-24), "hour", 1)
        };
    }
}
