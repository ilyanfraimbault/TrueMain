using Data.Metrics.Mongo;
using MongoDB.Driver;

namespace Data.Logging.Mongo;

/// <summary>
/// Migrations of collections whose shape changed under a running deployment: superseded
/// unique indexes to drop and documents to backfill, each run by its store before it creates
/// the current indexes, and each a no-op once applied. Kept apart so they can be deleted in one
/// place once production is confirmed to carry none of the old shapes.
/// </summary>
internal static class MongoLegacyCleanup
{
    /// <summary>
    /// The <c>riot_api_call_rollups</c> upsert key widened twice — callerProcess (#1035), then
    /// route (#1458) — so one minute/endpoint/status now upserts one document per caller and
    /// host. Each older unique index would reject the extra documents as duplicates.
    /// </summary>
    public static async Task RetireRiotApiCallRollupKeysAsync(
        IMongoCollection<RiotApiCallRollupDocument> rollups,
        CancellationToken ct)
    {
        await MongoIndexes.DropIfExistsAsync(rollups, "ux_bucket_endpoint_status", ct);
        await MongoIndexes.DropIfExistsAsync(rollups, "ux_bucket_endpoint_status_caller", ct);
    }

    /// <summary>
    /// #1023 widened the <c>db_table_size_snapshots</c> upsert key with the engine.
    /// </summary>
    public static async Task RetirePreEngineTableSnapshotsAsync(
        IMongoCollection<DbTableSizeSnapshotDocument> snapshots,
        CancellationToken ct)
    {
        // The pre-existing (snapshotDateUtc, tableName) unique index has to go: process_runs
        // and seed_requests were both a Postgres table and a Mongo collection, and under the
        // old index the second engine written each day would collide with the first. Dropped
        // before the new one is created so the collection is never left with a constraint the
        // writer cannot satisfy.
        await MongoIndexes.DropIfExistsAsync(snapshots, "ux_date_table", ct);

        // Stamp the engine onto the documents written before #1023. They are Postgres readings
        // by construction, and without the field the writer's engine-filtered upsert would not
        // match them: it would insert a *second* document for the same day and table, and the
        // read sums per day, so every backfilled day would silently double. Matches nothing
        // from the second run on.
        await snapshots.UpdateManyAsync(
            Builders<DbTableSizeSnapshotDocument>.Filter.Exists(doc => doc.Engine, exists: false),
            Builders<DbTableSizeSnapshotDocument>.Update.Set(doc => doc.Engine, StorageEngines.Postgres),
            cancellationToken: ct);
    }
}
