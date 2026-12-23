using Observability.Logging;
using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops.Diagnostics;

/// <summary>
/// Reads persisted diagnostic logs for the admin <c>/ops/logs</c> panel. A thin adapter: the Mongo
/// filter semantics live in Observability's <see cref="MongoLogQuery"/>; this normalises the paging and maps
/// <see cref="MongoLogPage"/> onto the <see cref="LogsReadModel"/> contract. <c>level</c> is a
/// <b>minimum</b>, <c>category</c> a prefix match, <c>search</c> matches message or exception
/// case-insensitively, <c>eventType</c> and <c>process</c> ("Api"/"Ingestor") are case-insensitive
/// exact matches, and <c>hasException</c> keeps rows carrying an exception. The known event and
/// process names ride on every response from the static <see cref="OpsEvents"/> /
/// <see cref="LogProcesses"/> catalogs, not a Mongo <c>distinct</c>.
/// </summary>
public sealed class LogsQueryService(MongoLogQuery query)
{
    private const int DefaultPageSize = 50;
    private const int MaxPageSize = 200;

    public async Task<LogsReadModel> GetAsync(
        string? level,
        string? category,
        DateTime? since,
        string? search,
        string? eventType,
        string? process,
        bool? hasException,
        PageRequest paging,
        CancellationToken ct)
    {
        var effective = paging.Normalize(DefaultPageSize, MaxPageSize);
        var result = await query.GetAsync(
            level, category, since, search, eventType, process, hasException, effective.Page, effective.PageSize, ct);

        return new LogsReadModel
        {
            Entries = result.Entries
                .Select(row => new LogEntryReadModel
                {
                    Id = row.Id,
                    TimestampUtc = row.TimestampUtc,
                    Level = row.Level,
                    Category = row.Category,
                    Message = row.Message,
                    Exception = row.Exception,
                    ProcessName = row.ProcessName,
                    Host = row.Host,
                    EventType = row.EventType,
                    TraceId = row.TraceId,
                    RequestMethod = row.RequestMethod,
                    RequestPath = row.RequestPath,
                    StatusCode = row.StatusCode,
                    DurationMs = row.DurationMs
                })
                .ToList(),
            Total = result.Total,
            Page = effective.Page,
            PageSize = effective.PageSize,
            EventTypes = OpsEvents.KnownEventTypes,
            Processes = LogProcesses.KnownProcessNames
        };
    }
}
