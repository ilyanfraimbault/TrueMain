using Core.Options;
using Data;
using Microsoft.Extensions.Options;
using Observability.Ops;
using TrueMain.Options;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Health;

namespace TrueMain.Services.Ops.DataQuality;

/// <summary>
/// Measures the data-quality detectors. The judgement lives in the pure
/// <see cref="DataQualityDetectorEvaluator"/>; each family's queries and card wording live in its
/// own class (<see cref="DuplicateDimensionsDetector"/>, <see cref="AggregateFreshnessDetector"/>,
/// <see cref="OrphanParticipantsDetector"/>, <see cref="IngestionLagDetector"/>,
/// <see cref="RowSanityDetector"/>); this runs them and contains their failures.
/// </summary>
/// <remarks>
/// <para>
/// Read-only. Duplicate dimension rows are not creatable: the schema enforces each
/// dimension's canonical identity, and the card groups on the expressions those constraints use
/// (<c>Data.DataQuality.ChampionDimensionCanonicalKeys</c>), so a non-zero count means a
/// constraint went missing, not that a repair is owed.
/// </para>
/// <para>
/// The panel loads on a page view, so no detector may run a scan it cannot afford: the orphan
/// detector samples the newest matches per platform through
/// <c>IX_matches_platform_queue_game_start</c>, and the per-champion freshness breakdown, the one
/// grouped scan, is a separate endpoint behind a click. The other counts cost what
/// <see cref="OverviewQueryService"/> already runs.
/// </para>
/// <para>
/// Failure is not a pass: a detector whose query throws yields <c>unknown</c> with the reason, so
/// one broken detector neither blinds the others nor fails the panel. They share one
/// <see cref="TrueMainDbContext"/>, so they run one after another.
/// </para>
/// </remarks>
public sealed class DataQualityDetectorsQueryService(
    TrueMainDbContext db,
    IProcessRunStore processRunStore,
    IOptions<DataQualityDetectorOptions> options,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    TimeProvider timeProvider,
    Measurements<DataQualityDetectorsQueryService> measurements)
{
    private readonly AggregateFreshnessDetector _aggregateFreshness = new(db, processRunStore);

    /// <summary>
    /// Runs every detector and returns one card each. A detector whose query fails
    /// reports <c>unknown</c> with the reason rather than failing the whole panel.
    /// </summary>
    public async Task<DataQualityDetectorsReadModel> GetDetectorsAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var settings = options.Value;

        var detectors = new List<DataQualityDetectorReadModel>
        {
            await SafeAsync(
                "duplicateDimensionRows",
                "Duplicate dimension rows",
                () => new DuplicateDimensionsDetector(db).BuildAsync(settings, ct),
                ct),
            await SafeAsync(
                "aggregateFreshness",
                "Aggregate freshness",
                () => _aggregateFreshness.BuildAsync(settings, now, ct),
                ct),
            await SafeAsync(
                "orphanParticipants",
                "Orphan participants & harvest",
                () => new OrphanParticipantsDetector(db, processRunStore, mainAnalysisOptions)
                    .BuildAsync(settings, now, ct),
                ct),
            await SafeAsync(
                "ingestionLag",
                "Ingestion lag & queues",
                () => new IngestionLagDetector(db, mainAnalysisOptions).BuildAsync(settings, now, ct),
                ct),
            await SafeAsync(
                "rowSanity",
                "Row-level sanity",
                () => new RowSanityDetector(db, mainAnalysisOptions).BuildAsync(settings, ct),
                ct)
        };

        return new DataQualityDetectorsReadModel
        {
            Detectors = detectors,
            EvaluatedAtUtc = now
        };
    }

    /// <summary>
    /// The on-demand per-champion aggregate-freshness breakdown, kept off the page-load
    /// payload because it is the one measurement needing a grouped scan of
    /// <c>champion_aggregate_scopes</c>.
    /// </summary>
    public Task<AggregateFreshnessReadModel> GetAggregateFreshnessAsync(CancellationToken ct)
        => _aggregateFreshness.GetBreakdownAsync(options.Value, timeProvider.GetUtcNow().UtcDateTime, ct);

    private async Task<DataQualityDetectorReadModel> SafeAsync(
        string key,
        string title,
        Func<Task<DataQualityDetectorReadModel>> build,
        CancellationToken ct)
    {
        // One broken query must not blind the other detectors, nor read as green.
        var detector = await measurements.TryAsync($"Data-quality detector {key}", build, ct);
        return detector.IsMeasured
            ? detector.Value!
            : new DataQualityDetectorReadModel
            {
                Key = key,
                Title = title,
                Status = DetectorStatus.Unknown,
                CountLabel = string.Empty,
                Headline = "This detector could not be measured.",
                UnknownReason = detector.UnknownReason,
                SourceNote = "The measurement failed; the panel reports unknown rather than a pass."
            };
    }
}
