using Data.Logging.Mongo;
using MongoDB.Driver;

namespace Data.Metrics.Mongo;

/// <summary>
/// Mongo adapter for the hourly candidate-stock snapshots (#1403), the same
/// direct-call shape as <see cref="DbStorageSnapshotStore"/>: one write per pipeline
/// run, driven by an ingestor step rather than by a channel.
/// </summary>
internal sealed class CandidateStockSnapshotStore(MongoLogContext context) : ICandidateStockSnapshotStore
{
    private static readonly BulkWriteOptions UnorderedBulk = new() { IsOrdered = false };

    private readonly EnsureOnce _indexes = new();

    public async Task<int> UpsertHourAsync(
        DateTime capturedAtUtc,
        IReadOnlyList<CandidateStockSample> samples,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(samples);

        // Mongo is optional in every environment, so a missing connection must cost
        // the caller nothing rather than throwing through the pipeline.
        if (!context.IsActive || samples.Count == 0)
        {
            return 0;
        }

        await _indexes.RunAsync(EnsureIndexesAsync, ct);

        var hour = TruncateToHour(capturedAtUtc);

        var writes = new List<WriteModel<CandidateStockSnapshotDocument>>(samples.Count);
        foreach (var sample in samples)
        {
            var filter = Builders<CandidateStockSnapshotDocument>.Filter.And(
                Builders<CandidateStockSnapshotDocument>.Filter.Eq(doc => doc.SnapshotHourUtc, hour),
                Builders<CandidateStockSnapshotDocument>.Filter.Eq(doc => doc.PlatformId, sample.PlatformId),
                Builders<CandidateStockSnapshotDocument>.Filter.Eq(doc => doc.Status, sample.Status));

            // $set, not $inc: a snapshot is an absolute reading, and the run that
            // writes it last in an hour is the one that should win. The key fields come
            // from the filter on insert, so setting them here too would conflict.
            var update = Builders<CandidateStockSnapshotDocument>.Update
                .Set(doc => doc.Count, sample.Count)
                .Set(doc => doc.Accounts, sample.Accounts)
                .Set(doc => doc.CapturedAtUtc, capturedAtUtc);

            writes.Add(new UpdateOneModel<CandidateStockSnapshotDocument>(filter, update) { IsUpsert = true });
        }

        await context.CandidateStockSnapshots.BulkWriteAsync(writes, UnorderedBulk, ct);
        return writes.Count;
    }

    public async Task<IReadOnlyList<CandidateStockSnapshotPoint>> GetHistoryAsync(
        DateTime sinceUtc,
        CancellationToken ct)
    {
        if (!context.IsActive)
        {
            return [];
        }

        var since = TruncateToHour(sinceUtc);

        // Ordered oldest-first so the read side can walk the hours in order without
        // re-sorting; ix_snapshot_hour_desc serves the bound.
        var documents = await context.CandidateStockSnapshots
            .Find(doc => doc.SnapshotHourUtc >= since)
            .SortBy(doc => doc.SnapshotHourUtc)
            .ThenBy(doc => doc.PlatformId)
            .ThenBy(doc => doc.Status)
            .ToListAsync(ct);

        return documents
            .Select(doc => new CandidateStockSnapshotPoint(
                DateTime.SpecifyKind(doc.SnapshotHourUtc, DateTimeKind.Utc),
                doc.PlatformId,
                doc.Status,
                doc.Count,
                doc.Accounts))
            .ToList();
    }

    private static DateTime TruncateToHour(DateTime instant)
        => new(instant.Year, instant.Month, instant.Day, instant.Hour, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Creates the supporting indexes for the <c>candidate_stock_snapshots</c>
    /// collection idempotently (#1403): a unique
    /// <c>(snapshotHourUtc, platformId, status)</c> compound so the hour-keyed upsert
    /// targets exactly one document per series per hour, a descending
    /// <c>snapshotHourUtc</c> index for the window scan every read performs, and the
    /// reconciled TTL index enforcing
    /// <see cref="MongoLoggingOptions.CandidateStockSnapshotsRetention"/>. Called on
    /// the snapshot step's first run; safe to re-run.
    /// </summary>
    private async Task EnsureIndexesAsync(CancellationToken ct)
    {
        var models = new List<CreateIndexModel<CandidateStockSnapshotDocument>>
        {
            // The upsert key: one document per (platform, status) per hour. Unique, so
            // two ingestor containers running concurrently — which is exactly what the
            // two-lane split (#1362) produces — cannot split an hour into duplicate
            // documents and double the level the panel draws.
            new(Builders<CandidateStockSnapshotDocument>.IndexKeys
                    .Ascending(doc => doc.SnapshotHourUtc)
                    .Ascending(doc => doc.PlatformId)
                    .Ascending(doc => doc.Status),
                new CreateIndexOptions { Name = "ux_hour_platform_status", Unique = true }),
            // Every read is "the last N days", so the window lower bound is served
            // descending, newest first.
            new(Builders<CandidateStockSnapshotDocument>.IndexKeys.Descending(doc => doc.SnapshotHourUtc),
                new CreateIndexOptions { Name = "ix_snapshot_hour_desc" })
        };

        await context.CandidateStockSnapshots.Indexes.CreateManyAsync(models, ct);

        await MongoIndexes.ReconcileTtlAsync(
            context.CandidateStockSnapshots,
            doc => doc.SnapshotHourUtc,
            context.Options.CandidateStockSnapshotsRetention,
            ct);
    }
}
