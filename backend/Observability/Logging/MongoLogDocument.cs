using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Observability.Logging;

/// <summary>
/// A single diagnostic log record persisted in the <c>logs</c> collection. Written by
/// <see cref="MongoLogSink"/> draining the bounded channel and read back by <see cref="MongoLogQuery"/>
/// for the admin <c>/ops/logs</c> panel.
/// </summary>
/// <remarks>
/// A native TTL index on <see cref="TimestampUtc"/> enforces retention (see <see cref="MongoLogContext"/>).
/// </remarks>
public sealed class MongoLogDocument
{
    /// <summary>
    /// Server-generated ObjectId, surfaced as a 24-char hex string on <c>/ops/logs</c>.
    /// </summary>
    [BsonId]
    public ObjectId Id { get; set; }

    [BsonElement("timestampUtc")]
    public DateTime TimestampUtc { get; set; }

    /// <summary>The <c>Microsoft.Extensions.Logging.LogLevel</c> name (e.g. "Warning").</summary>
    [BsonElement("level")]
    public string Level { get; set; } = string.Empty;

    /// <summary>The logger category (typically the source type's full name).</summary>
    [BsonElement("category")]
    public string Category { get; set; } = string.Empty;

    [BsonElement("message")]
    public string Message { get; set; } = string.Empty;

    [BsonElement("exception")]
    [BsonIgnoreIfNull]
    public string? Exception { get; set; }

    [BsonElement("processName")]
    [BsonIgnoreIfNull]
    public string? ProcessName { get; set; }

    [BsonElement("host")]
    [BsonIgnoreIfNull]
    public string? Host { get; set; }

    [BsonElement("eventId")]
    [BsonIgnoreIfNull]
    public int? EventId { get; set; }

    /// <summary>
    /// The registered ops-event name (see <c>Observability.Logging.OpsEvents</c>) when this record is a named domain
    /// event; null for plain diagnostics. Optional (<c>BsonIgnoreIfNull</c>) so rows written before the field
    /// existed keep deserializing.
    /// </summary>
    [BsonElement("eventType")]
    [BsonIgnoreIfNull]
    public string? EventType { get; set; }

    /// <summary>
    /// <c>HttpContext.TraceIdentifier</c> of the request the record was written during: the <c>traceId</c> a
    /// ProblemDetails response hands the client, so a reported error can be found here. Null outside a request.
    /// </summary>
    [BsonElement("traceId")]
    [BsonIgnoreIfNull]
    public string? TraceId { get; set; }

    /// <summary>HTTP method of the request the record belongs to; null outside a request.</summary>
    [BsonElement("requestMethod")]
    [BsonIgnoreIfNull]
    public string? RequestMethod { get; set; }

    /// <summary>Path (and query, when the writer included it) of the request the record belongs to.</summary>
    [BsonElement("requestPath")]
    [BsonIgnoreIfNull]
    public string? RequestPath { get; set; }

    /// <summary>Status code the request answered with, when the writer knew it.</summary>
    [BsonElement("statusCode")]
    [BsonIgnoreIfNull]
    public int? StatusCode { get; set; }

    /// <summary>How long the request took, in milliseconds, when the writer measured it.</summary>
    [BsonElement("durationMs")]
    [BsonIgnoreIfNull]
    public long? DurationMs { get; set; }
}
