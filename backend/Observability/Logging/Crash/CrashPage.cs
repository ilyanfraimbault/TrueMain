namespace Observability.Logging.Crash;

/// <summary>A page of crash rows plus the unpaged total.</summary>
public sealed record CrashPage(IReadOnlyList<CrashRow> Entries, long Total);

/// <summary>
/// A single crash as read from Mongo. <see cref="Id"/> is the 24-char hex string of
/// the document's ObjectId; <see cref="Source"/> is the <see cref="CrashSource"/>
/// name. For an unclean shutdown the exception fields are null and the memory fields
/// carry the dead run's last-known snapshot.
/// </summary>
public sealed record CrashRow(
    string Id,
    string ReportId,
    DateTime TimestampUtc,
    string ProcessName,
    string Source,
    string? ExceptionType,
    string? Message,
    string? StackTrace,
    IReadOnlyList<CrashExceptionInfo> InnerExceptions,
    string? Host,
    string? OsDescription,
    double UptimeSeconds,
    string? RuntimeVersion,
    string? AppVersion,
    long WorkingSetBytes,
    long TotalManagedMemoryBytes,
    int Gen0Collections,
    int Gen1Collections,
    int Gen2Collections,
    int? ExitCode,
    IReadOnlyList<CrashLogTailEntry> RecentLogTail);
