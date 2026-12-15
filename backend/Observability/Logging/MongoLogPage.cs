namespace Observability.Logging;

/// <summary>A page of diagnostic log rows plus the unpaged total.</summary>
public sealed record MongoLogPage(IReadOnlyList<MongoLogRow> Entries, long Total);

/// <summary>
/// A single diagnostic log row as read from Mongo. <see cref="Id"/> is the
/// 24-char hex string form of the document's ObjectId. <see cref="EventType"/> is
/// the registered ops-event name when the row is a named domain event. The
/// trailing request fields are set when the row was written during an HTTP request.
/// </summary>
public sealed record MongoLogRow(
    string Id,
    DateTime TimestampUtc,
    string Level,
    string Category,
    string Message,
    string? Exception,
    string? ProcessName,
    string? Host,
    string? EventType,
    string? TraceId = null,
    string? RequestMethod = null,
    string? RequestPath = null,
    int? StatusCode = null,
    long? DurationMs = null);
