using System.Globalization;
using Core.Lol.Patches;
using Data;
using Data.Pipeline;
using Microsoft.EntityFrameworkCore;
using Observability.Ops;
using TrueMain.Options;
using TrueMain.ReadModels.Ops;

namespace TrueMain.Services.Ops.DataQuality;

/// <summary>
/// The aggregate-freshness detector: the newest successful run per aggregation fold for the card,
/// and the per-champion breakdown (the one grouped scan of <c>champion_aggregate_scopes</c>) behind
/// its own on-demand endpoint.
/// </summary>
internal sealed class AggregateFreshnessDetector(TrueMainDbContext db, IProcessRunStore processRunStore)
{
    /// <summary>
    /// The folds whose freshness the panel judges. Only the aggregations: ingestion has its own detector
    /// (newest match per platform), and a process that legitimately runs rarely would sit amber here.
    /// </summary>
    private static readonly string[] AggregationProcessNames =
        PipelineCatalog.Steps.Where(step => step.IsMatchFold).Select(step => step.Name).ToArray();

    public async Task<DataQualityDetectorReadModel> BuildAsync(
        DataQualityDetectorOptions settings,
        DateTime now,
        CancellationToken ct)
    {
        var lastSuccesses = await processRunStore.GetLatestPerProcessAsync(
            AggregationProcessNames, onlySuccesses: true, ct);

        var byProcess = lastSuccesses.ToDictionary(
            run => run.ProcessName,
            run => run.FinishedAtUtc,
            StringComparer.Ordinal);

        var rows = new List<DataQualityDetectorRowReadModel>();
        long stale = 0;

        foreach (var processName in AggregationProcessNames)
        {
            var last = byProcess.TryGetValue(processName, out var value) ? value : (DateTime?)null;
            var age = DataQualityDetectorEvaluator.AgeHours(last, now);
            var status = DataQualityDetectorEvaluator.Classify(
                age,
                settings.AggregationStaleAmberHours,
                settings.AggregationStaleRedHours);

            if (status is DetectorStatus.Amber or DetectorStatus.Red)
            {
                stale++;
            }

            rows.Add(new DataQualityDetectorRowReadModel
            {
                Label = processName,
                Status = status,
                Value = age,
                ValueLabel = DataQualityDetectorEvaluator.FormatAge(age),
                Note = last is null
                    ? "No successful run on record — the fold has never completed, or its runs predate process_runs."
                    : null
            });
        }

        var freshnessStatus = DataQualityDetectorEvaluator.Worst(rows.Select(row => row.Status));

        return new DataQualityDetectorReadModel
        {
            Key = "aggregateFreshness",
            Title = "Aggregate freshness",
            Status = freshnessStatus,
            Count = stale,
            CountLabel = "aggregations past their staleness line",
            // Worded from the verdict, not the count: an empty process_runs table must not read as "every
            // aggregation completed".
            Headline = freshnessStatus switch
            {
                DetectorStatus.Green => "Every aggregation completed within its expected cadence.",
                DetectorStatus.Unknown => "Some aggregations have never recorded a successful run, so their freshness is unmeasured.",
                _ => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{stale} aggregation(s) have not completed recently — champion pages are serving numbers older than the matches behind them.")
            },
            SourceNote = "Last successful run per aggregation from process_runs (one grouped read of a small table). "
                + "The per-champion breakdown is a separate on-demand endpoint because it needs a grouped scan of champion_aggregate_scopes.",
            Rows = rows,
            Thresholds =
            [
                DetectorCards.Threshold("time since last success", settings.AggregationStaleAmberHours, settings.AggregationStaleRedHours, DetectorThresholdUnit.Hours)
            ],
            HasDrillDownEndpoint = true
        };
    }

    /// <summary>The on-demand per-champion breakdown behind the card's drill-down.</summary>
    public async Task<AggregateFreshnessReadModel> GetBreakdownAsync(
        DataQualityDetectorOptions settings,
        DateTime now,
        CancellationToken ct)
    {
        var patchCount = Math.Max(1, settings.FreshnessPatchCount);
        var championLimit = Math.Max(1, settings.FreshnessChampionLimit);

        // Every stored GameVersion, indexed by the patch it normalises onto. Only the newest patches are
        // judged: older ones are frozen by design and can never be refreshed, so calling them stale is
        // noise that never clears.
        var storedVersions = await db.ChampionAggregateScopes
            .AsNoTracking()
            .Select(scope => scope.GameVersion)
            .Distinct()
            .ToListAsync(ct);

        var versionsByPatch = storedVersions
            .Where(version => PatchVersion.TryParse(version, out _))
            .GroupBy(PatchVersion.Normalize, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        var newestPatches = versionsByPatch.Keys
            .OrderByDescending(PatchVersion.Parse)
            .Take(patchCount)
            .ToList();

        if (newestPatches.Count == 0)
        {
            return new AggregateFreshnessReadModel
            {
                StaleAfterHours = settings.AggregationStaleAmberHours,
                EvaluatedAtUtc = now
            };
        }

        // Filter on the values the column actually holds, resolved above, not on an assumed shape: the
        // aggregation normalises on write, so a `StartsWith("16.15.")` match would select nothing.
        var scopeVersions = newestPatches.SelectMany(patch => versionsByPatch[patch]).ToList();

        var rows = await db.ChampionAggregateScopes
            .AsNoTracking()
            .Where(scope => scopeVersions.Contains(scope.GameVersion))
            .GroupBy(scope => new { scope.ChampionId, scope.GameVersion })
            .Select(group => new
            {
                group.Key.ChampionId,
                group.Key.GameVersion,
                LastAggregatedAtUtc = group.Max(scope => scope.AggregatedAtUtc),
                ScopeRows = group.LongCount()
            })
            .ToListAsync(ct);

        // One reading per champion and patch, collapsing GameVersion values that normalise onto one patch.
        var champions = rows
            .GroupBy(row => new { row.ChampionId, Patch = PatchVersion.Normalize(row.GameVersion) })
            .Select(group =>
            {
                var last = group.Max(row => row.LastAggregatedAtUtc);
                var age = DataQualityDetectorEvaluator.AgeHours(last, now) ?? 0;

                return new ChampionFreshnessRowReadModel
                {
                    ChampionId = group.Key.ChampionId,
                    Patch = group.Key.Patch,
                    LastAggregatedAtUtc = last,
                    AgeHours = age,
                    ScopeRows = group.Sum(row => row.ScopeRows),
                    Status = DataQualityDetectorEvaluator
                        .Classify(age, settings.AggregationStaleAmberHours, settings.AggregationStaleRedHours)
                        
                };
            })
            .OrderByDescending(row => row.AgeHours)
            .ThenBy(row => row.ChampionId)
            .ToList();

        return new AggregateFreshnessReadModel
        {
            Patches = newestPatches,
            Champions = [.. champions.Take(championLimit)],
            ChampionCount = champions.Select(row => row.ChampionId).Distinct().Count(),
            StaleChampionCount = champions.Count(row => row.AgeHours >= settings.AggregationStaleAmberHours),
            StaleAfterHours = settings.AggregationStaleAmberHours,
            EvaluatedAtUtc = now
        };
    }
}
