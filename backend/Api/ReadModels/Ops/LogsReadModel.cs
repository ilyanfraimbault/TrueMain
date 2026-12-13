namespace TrueMain.ReadModels.Ops;

/// <summary>
/// A page of persisted application and process logs, newest first. <see cref="Total"/> counts
/// every row matching the active filters, for the pager.
/// </summary>
public sealed record LogsReadModel
{
    public IReadOnlyList<LogEntryReadModel> Entries { get; init; } = [];

    public long Total { get; init; }

    public int Page { get; init; }

    public int PageSize { get; init; }

    /// <summary>
    /// Every known ops-event name (the static <c>OpsEvents</c> catalog), so the event filter needs no
    /// Mongo <c>distinct</c> per load. Independent of the active filters.
    /// </summary>
    public IReadOnlyList<string> EventTypes { get; init; } = [];

    /// <summary>
    /// The producing processes ("Api", "Ingestor"): a static catalog, independent of the filters.
    /// </summary>
    public IReadOnlyList<string> Processes { get; init; } = [];
}

/// <summary>
/// A single persisted log line. <see cref="Level"/> is the
/// <c>Microsoft.Extensions.Logging.LogLevel</c> name; <see cref="Exception"/> is the formatted
/// exception, if any; <see cref="ProcessName"/> is the producing host, when stamped.
/// </summary>
public sealed record LogEntryReadModel
{
    /// <summary>
    /// The Mongo ObjectId, as a 24-char hex string.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    public DateTime TimestampUtc { get; init; }

    public string Level { get; init; } = string.Empty;

    public string Category { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    public string? Exception { get; init; }

    public string? ProcessName { get; init; }

    public string? Host { get; init; }

    /// <summary>
    /// The registered ops-event name (e.g. <c>CandidateValidated</c>) when this row is a named
    /// domain event; null for plain diagnostics.
    /// </summary>
    public string? EventType { get; init; }

    /// <summary>
    /// <c>HttpContext.TraceIdentifier</c> of the request the row was written during: the
    /// <c>traceId</c> of the ProblemDetails the client received. Null outside a request.
    /// </summary>
    public string? TraceId { get; init; }

    /// <summary>HTTP method of the request the row belongs to.</summary>
    public string? RequestMethod { get; init; }

    /// <summary>Path of the request the row belongs to, with its query when the writer included it.</summary>
    public string? RequestPath { get; init; }

    /// <summary>Status code the request answered with, when known.</summary>
    public int? StatusCode { get; init; }

    /// <summary>Request duration in milliseconds, when measured.</summary>
    public long? DurationMs { get; init; }
}
