using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Observability.Logging;

/// <summary>
/// Read query over the diagnostic <c>logs</c> collection backing the admin <c>/ops/logs</c> panel.
/// Filter semantics:
/// <list type="bullet">
///   <item><c>level</c> is a <b>minimum</b> threshold (Warning ⇒ Warning+Error+Critical).</item>
///   <item><c>category</c> is a case-insensitive <b>prefix</b> match.</item>
///   <item><c>search</c> is a case-insensitive <b>substring</b> match on message OR exception.</item>
///   <item><c>since</c> is a lower bound on the timestamp; results are newest-first.</item>
///   <item><c>eventType</c> is a case-insensitive <b>exact</b> match on the ops-event name; rows that are
///   not named events never match.</item>
///   <item><c>process</c> is a case-insensitive <b>exact</b> match on the producing process name
///   ("Api" / "Ingestor"); rows without a stamped process never match.</item>
///   <item><c>hasException</c> true restricts to rows carrying a formatted exception; false/null applies
///   no exception filter.</item>
/// </list>
/// </summary>
public sealed class MongoLogQuery(MongoLogContext context) : IMongoLogQuery
{
    private const int DefaultPageSize = 50;
    private const int MinPageSize = 1;
    private const int MaxPageSize = 200;

    private static readonly FilterDefinitionBuilder<MongoLogDocument> Filter =
        Builders<MongoLogDocument>.Filter;

    public async Task<MongoLogPage> GetAsync(
        string? level,
        string? category,
        DateTime? since,
        string? search,
        string? eventType,
        string? process,
        bool? hasException,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        var effectivePage = Math.Max(1, page ?? 1);
        var effectivePageSize = Math.Clamp(pageSize ?? DefaultPageSize, MinPageSize, MaxPageSize);

        if (!context.IsActive)
        {
            return new MongoLogPage([], 0, effectivePage, effectivePageSize);
        }

        var filter = BuildFilter(level, category, since, search, eventType, process, hasException);

        var total = await context.Logs.CountDocumentsAsync(filter, cancellationToken: ct);

        var documents = await context.Logs
            .Find(filter)
            // Newest first; _id breaks ties so paging is stable when several rows
            // share a timestamp (ObjectId is monotonic within a process).
            .Sort(Builders<MongoLogDocument>.Sort
                .Descending(doc => doc.TimestampUtc)
                .Descending(doc => doc.Id))
            .Skip((effectivePage - 1) * effectivePageSize)
            .Limit(effectivePageSize)
            .ToListAsync(ct);

        var rows = documents.Select(doc => new MongoLogRow(
            doc.Id.ToString(),
            doc.TimestampUtc,
            doc.Level,
            doc.Category,
            doc.Message,
            doc.Exception,
            doc.ProcessName,
            doc.Host,
            doc.EventType,
            doc.TraceId,
            doc.RequestMethod,
            doc.RequestPath,
            doc.StatusCode,
            doc.DurationMs)).ToList();

        return new MongoLogPage(rows, total, effectivePage, effectivePageSize);
    }

    private static FilterDefinition<MongoLogDocument> BuildFilter(
        string? level,
        string? category,
        DateTime? since,
        string? search,
        string? eventType,
        string? process,
        bool? hasException)
    {
        var filters = new List<FilterDefinition<MongoLogDocument>>();

        var levelNames = ResolveLevelThresholdNames(level);
        if (levelNames is not null)
        {
            filters.Add(Filter.In(doc => doc.Level, levelNames));
        }

        var normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        if (normalizedCategory is not null)
        {
            // Prefix match: categories are dotted logger names. Anchored and escaped so the term matches literally.
            var pattern = new BsonRegularExpression(
                $"^{Regex.Escape(normalizedCategory)}", "i");
            filters.Add(Filter.Regex(doc => doc.Category, pattern));
        }

        if (since is not null)
        {
            filters.Add(Filter.Gte(doc => doc.TimestampUtc, since.Value));
        }

        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (normalizedSearch is not null)
        {
            // Escaped so user-supplied metacharacters stay literal. message/exception are unindexed, so this regex
            // is a collection scan; a $text (or Atlas Search) index is the fix if search becomes hot.
            var pattern = new BsonRegularExpression(Regex.Escape(normalizedSearch), "i");
            filters.Add(Filter.Or(
                Filter.Regex(doc => doc.Message, pattern),
                Filter.Regex(doc => doc.Exception, pattern)));
        }

        var normalizedEventType = string.IsNullOrWhiteSpace(eventType) ? null : eventType.Trim();
        if (normalizedEventType is not null)
        {
            // Case-insensitive, resolved against the static catalog in memory so the filter is an indexable $eq (a
            // case-insensitive regex cannot use the sparse ix_event_type index). An unknown name falls through and
            // matches nothing; rows without an eventType never match.
            var canonical = OpsEvents.KnownEventTypes.FirstOrDefault(name =>
                    string.Equals(name, normalizedEventType, StringComparison.OrdinalIgnoreCase))
                ?? normalizedEventType;
            filters.Add(Filter.Eq(doc => doc.EventType, canonical));
        }

        var normalizedProcess = string.IsNullOrWhiteSpace(process) ? null : process.Trim();
        if (normalizedProcess is not null)
        {
            // Case-insensitive, resolved against the known catalog in memory so the filter stays an indexable $eq;
            // an unknown name matches nothing. Rows without a stamped process never match.
            var canonical = LogProcesses.KnownProcessNames.FirstOrDefault(name =>
                    string.Equals(name, normalizedProcess, StringComparison.OrdinalIgnoreCase))
                ?? normalizedProcess;
            filters.Add(Filter.Eq(doc => doc.ProcessName, canonical));
        }

        if (hasException is true)
        {
            // Only rows carrying a formatted exception. False is a no-op rather than an exception-free filter:
            // operators want everything or only the exceptional rows.
            filters.Add(Filter.Ne(doc => doc.Exception, null));
        }

        return filters.Count == 0 ? Filter.Empty : Filter.And(filters);
    }

    /// <summary>
    /// Expands a requested level name into the set of <c>LogLevel</c> names at or
    /// above it (minimum-threshold semantics). Returns null when no level filter
    /// should apply: the value was blank or did not parse to a level.
    /// </summary>
    private static IReadOnlyList<string>? ResolveLevelThresholdNames(string? level)
    {
        if (string.IsNullOrWhiteSpace(level)
            || !Enum.TryParse<LogLevel>(level.Trim(), ignoreCase: true, out var minimum)
            || minimum == LogLevel.None)
        {
            return null;
        }

        return Enum.GetValues<LogLevel>()
            .Where(value => value != LogLevel.None && value >= minimum)
            .Select(value => value.ToString())
            .ToList();
    }
}
