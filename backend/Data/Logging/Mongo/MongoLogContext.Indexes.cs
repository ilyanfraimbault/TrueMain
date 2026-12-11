using Data.Logging.Crash;
using MongoDB.Driver;

namespace Data.Logging.Mongo;

/// <summary>
/// The idempotent index bootstrap of the logging pipeline's own collections (<c>logs</c>,
/// <c>audit_events</c>, <c>crashes</c>), run by <see cref="MongoLogSink"/> at startup. Every
/// other collection's indexes are ensured by the store that writes it.
/// </summary>
public sealed partial class MongoLogContext
{
    /// <summary>
    /// Creates the supporting indexes idempotently: a TTL index on the diagnostic
    /// <c>logs</c> collection (when a retention window is configured) plus the
    /// equality/range indexes backing the <c>/ops/logs</c> filters, and a
    /// timestamp index on <c>audit_events</c> for newest-first audit reads. Mongo
    /// <c>CreateMany</c>/<c>CreateOne</c> is a no-op when an *identical* index
    /// already exists, so the non-TTL indexes are safe to recreate on every
    /// startup.
    /// <para>
    /// The TTL index is special: re-issuing it with a different
    /// <c>expireAfterSeconds</c> would throw <c>IndexOptionsConflict</c> (a
    /// same-name/keys index with different options), which the sink swallows — so a
    /// changed <see cref="MongoLoggingOptions.LogsRetention"/> would silently never
    /// take effect. To make a retention change apply, this reconciles the TTL index
    /// explicitly (see <see cref="MongoIndexes.ReconcileTtlAsync"/>): it reads the existing
    /// index's <c>expireAfterSeconds</c> and, when it differs from the configured
    /// window, drops and recreates the index.
    /// </para>
    /// </summary>
    public async Task EnsureIndexesAsync(CancellationToken ct)
    {
        if (!IsActive)
        {
            return;
        }

        var logModels = new List<CreateIndexModel<MongoLogDocument>>
        {
            // Newest-first listing is the dominant read on /ops/logs; a descending
            // index on the timestamp serves the default page without a sort.
            new(Builders<MongoLogDocument>.IndexKeys.Descending(doc => doc.TimestampUtc),
                new CreateIndexOptions { Name = "ix_timestamp_desc" }),
            // Back the level / category equality + prefix filters.
            new(Builders<MongoLogDocument>.IndexKeys.Ascending(doc => doc.Level),
                new CreateIndexOptions { Name = "ix_level" }),
            new(Builders<MongoLogDocument>.IndexKeys.Ascending(doc => doc.Category),
                new CreateIndexOptions { Name = "ix_category" }),
            // Back the /ops/logs eventType filter. Sparse: only ops-event rows
            // carry the field (the overwhelming majority of diagnostics don't),
            // so the index stays tiny while sparing event-filtered reads a full
            // collection scan.
            new(Builders<MongoLogDocument>.IndexKeys.Ascending(doc => doc.EventType),
                new CreateIndexOptions { Name = "ix_event_type", Sparse = true }),
            // Back the /ops/logs process filter (#722) — an $eq on the stamped
            // producing host ("Api"/"Ingestor"), same shape as the crashes'
            // ix_process.
            new(Builders<MongoLogDocument>.IndexKeys.Ascending(doc => doc.ProcessName),
                new CreateIndexOptions { Name = "ix_process_name" })
        };

        await Logs.Indexes.CreateManyAsync(logModels, ct);

        // The TTL index is reconciled separately so a changed retention window
        // actually re-applies instead of conflicting and being silently swallowed.
        await MongoIndexes.ReconcileTtlAsync(Logs, doc => doc.TimestampUtc, Options.LogsRetention, ct);

        // audit_events: a descending timestamp index backs the newest-first audit read, and
        // (targetType, targetId, timestamp) one entity's history, the known-player panel's (#2288).
        await AuditEvents.Indexes.CreateManyAsync(
            [
                new CreateIndexModel<AuditEventDocument>(
                    Builders<AuditEventDocument>.IndexKeys.Descending(doc => doc.TimestampUtc),
                    new CreateIndexOptions { Name = "ix_timestamp_desc" }),
                new CreateIndexModel<AuditEventDocument>(
                    Builders<AuditEventDocument>.IndexKeys
                        .Ascending(doc => doc.TargetType)
                        .Ascending(doc => doc.TargetId)
                        .Descending(doc => doc.TimestampUtc),
                    new CreateIndexOptions { Name = "ix_target_timestamp" }),
            ],
            ct);

        // Routed through the same reconciler as every other collection even though
        // AuditRetention defaults to zero: at zero this is a no-op that only ever drops
        // a TTL index a previous configuration left behind, so today's behaviour
        // (indefinite retention) is unchanged. It is here so enabling a window is a
        // configuration change rather than a code change — #1023 requires every
        // collection to declare its retention, and this was the one that could not.
        await MongoIndexes.ReconcileTtlAsync(AuditEvents, doc => doc.TimestampUtc, Options.AuditRetention, ct);

        // crashes: a descending timestamp index for the newest-first listing, plus
        // equality indexes backing the process / source filters, and the reconciled
        // TTL index enforcing CrashesRetention (rare, high-value rows kept ~1 year).
        var crashModels = new List<CreateIndexModel<CrashReportDocument>>
        {
            new(Builders<CrashReportDocument>.IndexKeys.Descending(doc => doc.TimestampUtc),
                new CreateIndexOptions { Name = "ix_timestamp_desc" }),
            new(Builders<CrashReportDocument>.IndexKeys.Ascending(doc => doc.ProcessName),
                new CreateIndexOptions { Name = "ix_process" }),
            new(Builders<CrashReportDocument>.IndexKeys.Ascending(doc => doc.Source),
                new CreateIndexOptions { Name = "ix_source" })
        };

        await Crashes.Indexes.CreateManyAsync(crashModels, ct);

        await MongoIndexes.ReconcileTtlAsync(Crashes, doc => doc.TimestampUtc, Options.CrashesRetention, ct);
    }
}
