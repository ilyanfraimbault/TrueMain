using System.Globalization;
using Observability.Ops;
using TrueMain.Options;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Database;
using TrueMain.Services.Ops.DataQuality;

namespace TrueMain.Services.Ops.Health;

/// <summary>
/// The judgement half of the operator cockpit: turns the measured signals into per-tile verdicts
/// and one rolled-up answer, with no database and no clock, so the thresholds are testable without
/// a Postgres container, as for <see cref="StorageForecastCalculator"/>. It borrows <see cref="DetectorStatus"/> and its <c>Worst</c> precedence
/// on purpose: the cockpit's dots and the data-quality panel's must mean the same thing.
/// </summary>
internal static class PipelineHealthEvaluator
{
    /// <summary>Admin routes owning each signal's depth. The cockpit holds no detail itself.</summary>
    private const string ProcessesPath = "/processes";
    private const string DataQualityPath = "/data-quality";
    private const string DatabasePath = "/database";

    /// <summary>
    /// Judges the per-process rollup.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A failed or abandoned latest run is red; a process that never recorded a run is unknown, not
    /// amber, since that is an absence of measurement. How long ago a process last succeeded is not
    /// judged: cadences differ wildly, and a per-process expectation here would compete with the
    /// ingestion-lag detector and raw-data freshness, which own "the pipeline has stopped".
    /// </para>
    /// <para>
    /// A latest run still <c>Running</c> (a stale heartbeat already reads <c>Abandoned</c>) after a
    /// failure streak is amber: not a failure yet, but a green tile would hide a stuck process behind
    /// the run currently retrying.
    /// </para>
    /// </remarks>
    public static PipelineHealthSignalReadModel EvaluateProcesses(
        IReadOnlyList<ProcessHealthReadModel> processes,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(processes);

        if (processes.Count == 0)
        {
            return Unknown(
                "processes",
                "Processes",
                ProcessesPath,
                "No process is being tracked, so nothing could be judged.");
        }

        var broken = processes
            .Where(process => process.Status?.CountsAsFailure() == true)
            .ToList();
        var retrying = processes
            .Where(process => process.Status == ProcessRunStatus.Running && process.ConsecutiveFailures > 0)
            .ToList();
        var missing = processes.Where(process => process.Status is null).ToList();

        if (broken.Count > 0)
        {
            return new PipelineHealthSignalReadModel
            {
                Key = "processes",
                Title = "Processes",
                Status = DetectorStatus.Red,
                Headline = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Plural(broken.Count, "process", "processes")} of {processes.Count} last ended badly: {NameList(broken)}."),
                DetailPath = ProcessesPath
            };
        }

        if (retrying.Count > 0)
        {
            return new PipelineHealthSignalReadModel
            {
                Key = "processes",
                Title = "Processes",
                Status = DetectorStatus.Amber,
                Headline = RetryingHeadline(retrying, processes.Count, nowUtc),
                DetailPath = ProcessesPath
            };
        }

        if (missing.Count > 0)
        {
            return Unknown(
                "processes",
                "Processes",
                ProcessesPath,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Plural(missing.Count, "process", "processes")} of {processes.Count} have never recorded a run: {NameList(missing)}."));
        }

        return new PipelineHealthSignalReadModel
        {
            Key = "processes",
            Title = "Processes",
            Status = DetectorStatus.Green,
            Headline = string.Create(
                CultureInfo.InvariantCulture,
                $"All {processes.Count} processes last ran without failing."),
            DetailPath = ProcessesPath
        };
    }

    /// <summary>
    /// Rolls the data-quality detectors into one verdict from their own statuses, worded like the
    /// <c>/data-quality</c> page's opening line so the tile and its destination read the same.
    /// </summary>
    public static PipelineHealthSignalReadModel EvaluateDataQuality(DataQualityDetectorsReadModel detectors)
    {
        ArgumentNullException.ThrowIfNull(detectors);

        if (detectors.Detectors.Count == 0)
        {
            return Unknown(
                "dataQuality",
                "Data quality",
                DataQualityPath,
                "The detectors returned nothing, so no verdict could be formed.");
        }

        var statuses = detectors.Detectors.Select(detector => detector.Status).ToList();
        var worst = DataQualityDetectorEvaluator.Worst(statuses);
        if (worst == DetectorStatus.Unknown)
        {
            var unmeasured = detectors.Detectors
                .Where(detector => detector.Status == DetectorStatus.Unknown)
                .ToList();

            return Unknown(
                "dataQuality",
                "Data quality",
                DataQualityPath,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Plural(unmeasured.Count, "check", "checks")} of {detectors.Detectors.Count} could not be measured: {FirstReason(unmeasured)}"));
        }

        return new PipelineHealthSignalReadModel
        {
            Key = "dataQuality",
            Title = "Data quality",
            Status = worst,
            Headline = worst == DetectorStatus.Green
                ? string.Create(CultureInfo.InvariantCulture, $"All {detectors.Detectors.Count} checks pass.")
                : SeverityHeadline(statuses, "check", "checks", ofTotal: null),
            DetailPath = DataQualityPath
        };
    }

    /// <summary>
    /// Lifts one named detector out of the data-quality payload as its own tile, verbatim. Used for
    /// the ingestion-lag signal, which the cockpit wants at the top level.
    /// </summary>
    public static PipelineHealthSignalReadModel EvaluateDetectorAsSignal(
        DataQualityDetectorsReadModel detectors,
        string detectorKey,
        string signalKey,
        string title)
    {
        ArgumentNullException.ThrowIfNull(detectors);

        var detector = detectors.Detectors.FirstOrDefault(candidate => candidate.Key == detectorKey);
        if (detector is null)
        {
            return Unknown(
                signalKey,
                title,
                DataQualityPath,
                string.Create(CultureInfo.InvariantCulture, $"The '{detectorKey}' detector did not report."));
        }

        var status = detector.Status;

        return new PipelineHealthSignalReadModel
        {
            Key = signalKey,
            Title = title,
            Status = status,
            Headline = detector.Headline,
            UnknownReason = status == DetectorStatus.Unknown
                ? detector.UnknownReason ?? "The detector could not measure this."
                : null,
            DetailPath = DataQualityPath
        };
    }

    /// <summary>
    /// Judges the disk forecast, keeping its three absent states apart: the forecast is absent rather
    /// than guessed, and the tile must say which absence it is.
    /// </summary>
    public static PipelineHealthSignalReadModel EvaluateDiskForecast(
        DbStorageHistoryReadModel history,
        long configuredCapacityBytes,
        DateTime nowUtc,
        PipelineHealthOptions options)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(options);

        if (history.Daily.Count == 0)
        {
            return Unknown(
                "diskForecast",
                "Disk forecast",
                DatabasePath,
                "No storage snapshot has been recorded yet.");
        }

        if (configuredCapacityBytes <= 0)
        {
            return Unknown(
                "diskForecast",
                "Disk forecast",
                DatabasePath,
                "No disk capacity is configured (StorageHistory:DiskCapacityBytes), so no fill date can be projected.");
        }

        if (history.ComparableDays < 3)
        {
            return Unknown(
                "diskForecast",
                "Disk forecast",
                DatabasePath,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Only {Plural(history.ComparableDays, "day", "days")} of history measure the current engines — under the 3 needed to fit a growth rate."));
        }

        if (history.Forecast is null)
        {
            return Unknown(
                "diskForecast",
                "Disk forecast",
                DatabasePath,
                "Storage is flat or shrinking over the window, so no growth rate could be fitted.");
        }

        var nextCrossing = history.Forecast.Crossings
            .Where(crossing => crossing.ProjectedAtUtc is not null)
            .OrderBy(crossing => crossing.ProjectedAtUtc!.Value)
            .FirstOrDefault();

        if (nextCrossing is null)
        {
            return new PipelineHealthSignalReadModel
            {
                Key = "diskForecast",
                Title = "Disk forecast",
                Status = DetectorStatus.Green,
                Headline = "Growing, with no configured fill level projected within a century.",
                DetailPath = DatabasePath
            };
        }

        var daysAway = (nextCrossing.ProjectedAtUtc!.Value - nowUtc).TotalDays;

        // Fewer days is worse, the inverse of Classify's "more is worse", so the comparison is spelled out.
        var status = options.DiskForecastRedDays > 0 && daysAway <= options.DiskForecastRedDays
            ? DetectorStatus.Red
            : options.DiskForecastAmberDays > 0 && daysAway <= options.DiskForecastAmberDays
                ? DetectorStatus.Amber
                : DetectorStatus.Green;

        var headline = daysAway < 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Already past {nextCrossing.Percent:F0}% of capacity.")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{nextCrossing.Percent:F0}% of capacity in {daysAway:F0} days.");

        return new PipelineHealthSignalReadModel
        {
            Key = "diskForecast",
            Title = "Disk forecast",
            Status = status,
            Headline = headline,
            DetailPath = DatabasePath
        };
    }

    /// <summary>
    /// The single verdict: the worst signal, with the detectors' <c>red &gt; amber &gt; unknown &gt;
    /// green</c> precedence, plus the sentence above the tiles.
    /// </summary>
    public static (DetectorStatus Status, string Headline) Rollup(IReadOnlyList<PipelineHealthSignalReadModel> signals)
    {
        ArgumentNullException.ThrowIfNull(signals);

        if (signals.Count == 0)
        {
            return (DetectorStatus.Unknown, "No signal could be measured.");
        }

        var statuses = signals.Select(signal => signal.Status).ToList();
        var worst = DataQualityDetectorEvaluator.Worst(statuses);
        var unmeasured = statuses.Count(status => status == DetectorStatus.Unknown);

        var headline = worst switch
        {
            DetectorStatus.Green => string.Create(
                CultureInfo.InvariantCulture,
                $"All {signals.Count} signals pass."),
            DetectorStatus.Unknown => string.Create(
                CultureInfo.InvariantCulture,
                $"{Plural(unmeasured, "signal", "signals")} of {signals.Count} could not be measured."),
            _ => SeverityHeadline(statuses, "signal", "signals", ofTotal: signals.Count),
        };

        return (worst, headline);
    }

    /// <summary>
    /// Worst first, so the thing to act on is at the top. Ties keep the pipeline's own order.
    /// </summary>
    public static IReadOnlyList<PipelineHealthSignalReadModel> OrderBySeverity(
        IEnumerable<PipelineHealthSignalReadModel> signals)
    {
        ArgumentNullException.ThrowIfNull(signals);

        return signals
            .OrderByDescending(signal => signal.Status switch
            {
                DetectorStatus.Red => 3,
                DetectorStatus.Amber => 2,
                DetectorStatus.Unknown => 1,
                _ => 0
            })
            .ToList();
    }

    /// <summary>What alerts call a process with no recorded run.</summary>
    public const string MissingStatus = "Missing";

    private static PipelineHealthSignalReadModel Unknown(string key, string title, string detailPath, string reason)
        => new()
        {
            Key = key,
            Title = title,
            Status = DetectorStatus.Unknown,
            // The reason replaces the number: a zero here would read as a pass.
            Headline = reason,
            UnknownReason = reason,
            DetailPath = detailPath
        };

    /// <summary>
    /// Names each severity in its own word, the admin's labels ("failing", "needs attention"), so an
    /// amber signal is not called failing: "1 signal of 4 is failing, 2 need attention."
    /// </summary>
    private static string SeverityHeadline(
        IReadOnlyCollection<DetectorStatus> statuses,
        string singular,
        string plural,
        int? ofTotal)
    {
        var red = statuses.Count(status => status == DetectorStatus.Red);
        var amber = statuses.Count(status => status == DetectorStatus.Amber);
        var total = ofTotal is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" of {ofTotal}");
        var attention = amber == 1 ? "needs attention" : "need attention";

        if (red == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{Plural(amber, singular, plural)}{total} {attention}.");
        }

        var failing = string.Create(
            CultureInfo.InvariantCulture,
            $"{Plural(red, singular, plural)}{total} {(red == 1 ? "is" : "are")} failing");

        return amber == 0
            ? failing + "."
            : string.Create(CultureInfo.InvariantCulture, $"{failing}, {amber} {attention}.");
    }

    private static string RetryingHeadline(
        IReadOnlyList<ProcessHealthReadModel> retrying,
        int processCount,
        DateTime nowUtc)
    {
        if (retrying.Count == 1)
        {
            var process = retrying[0];
            var streak = process.ConsecutiveFailures == 1
                ? "failed its last run"
                : string.Create(CultureInfo.InvariantCulture, $"has failed {process.ConsecutiveFailures} runs in a row");
            var started = process.LastStartedAtUtc is { } startedAtUtc
                ? "; its current run started "
                  + DataQualityDetectorEvaluator.FormatAge(Math.Max(0, (nowUtc - startedAtUtc).TotalHours))
                : string.Empty;

            return string.Create(CultureInfo.InvariantCulture, $"{process.ProcessName} {streak}{started}.");
        }

        var names = string.Join(
            ", ",
            retrying.Select(process => string.Create(
                CultureInfo.InvariantCulture,
                $"{process.ProcessName} ({Plural(process.ConsecutiveFailures, "failure", "failures")})")));

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Plural(retrying.Count, "process", "processes")} of {processCount} are running again after failed runs: {names}.");
    }

    private static string Plural(int count, string singular, string plural)
        => string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? singular : plural)}");

    private static string NameList(IEnumerable<ProcessHealthReadModel> processes)
        => string.Join(", ", processes.Select(process => process.ProcessName));

    private static string FirstReason(IEnumerable<DataQualityDetectorReadModel> detectors)
        => detectors
               .Select(detector => detector.UnknownReason)
               .FirstOrDefault(reason => !string.IsNullOrWhiteSpace(reason))
           ?? "no reason reported.";
}
