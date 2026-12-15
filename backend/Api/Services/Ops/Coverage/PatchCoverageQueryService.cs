using Core.Lol.Map;
using Core.Lol.Patches;
using Core.Options;
using Data;
using Microsoft.Extensions.Options;
using TrueMain.Options;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Champions.Directory;

namespace TrueMain.Services.Ops.Coverage;

/// <summary>
/// Answers "is the current patch servable?".
/// </summary>
/// <remarks>
/// <para>
/// The coverage figure mirrors the public read exactly: <c>champion_aggregate_scopes</c> grouped
/// by <c>(champion, lane)</c> on the configured queue, lane-less rows dropped, against
/// <c>ChampionsList:MinSampleGames</c>, as
/// <see cref="Champions.Directory.ChampionSummariesQueryService"/> does. Anything else would
/// report on a bar the site does not enforce.
/// </para>
/// <para>
/// The current patch is the directory's own answer, asked of
/// <see cref="IChampionSummariesQueryService.GetServedPatchAsync"/>: a second resolution here would
/// drift from <c>ChampionsList:MinServablePatchLines</c> and name a patch the site does not serve.
/// </para>
/// <para>
/// No fold table is indexed on its patch column, so each per-patch rollup is a grouped scan:
/// affordable behind an explicit navigation, never on the overview. Each fold is measured in
/// isolation, so a slow or broken one reads <c>unknown</c> with its reason rather than failing the
/// page: a fold that cannot be measured is not an empty one. Nothing here reads the participant
/// table; callers get it through <see cref="CockpitPayloads.PatchCoverage"/>.
/// </para>
/// <para>
/// The per-patch reads live in <see cref="PatchCoverageMeasurements"/>, the fold rollups in
/// <see cref="PatchFoldMeasurements"/>, the judgement in <see cref="PatchCoverageEvaluator"/> and
/// the assembly in <see cref="PatchCoverageRows"/>; this class sequences them and contains their
/// failures.
/// </para>
/// </remarks>
public sealed class PatchCoverageQueryService(
    TrueMainDbContext db,
    IOptions<PatchCoverageOptions> options,
    IOptions<ChampionsListOptions> championsListOptions,
    IOptions<DataQualityDetectorOptions> detectorOptions,
    IOptions<MainAnalysisOptions> mainAnalysisOptions,
    IChampionSummariesQueryService summaries,
    TimeProvider timeProvider,
    Measurements<PatchCoverageQueryService> measurements)
{
    private readonly PatchCoverageMeasurements _measurements = new(db);
    private readonly PatchFoldMeasurements _folds = new(db, measurements);

    /// <summary>
    /// Ingestion, aggregate coverage against the public games floor, and per-fold state for the newest
    /// <c>PatchCoverage:PatchCount</c> patches.
    /// </summary>
    public async Task<PatchCoverageReadModel> GetAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var settings = options.Value;
        var queueId = (int)mainAnalysisOptions.Value.QueueId;
        var floor = Math.Max(0, championsListOptions.Value.MinSampleGames);
        var patchCount = Math.Max(1, settings.PatchCount);

        // Every stored GameVersion on the aggregate side, indexed by the patch it normalises onto:
        // filtering on an assumed shape rather than on the stored values is what silently empties a
        // breakdown.
        var scopeVersions = await _measurements.LoadScopeVersionsAsync(queueId, ct);

        var scopeVersionsByPatch = scopeVersions
            .Where(version => PatchVersion.TryParse(version, out _))
            .GroupBy(PatchVersion.Normalize, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        var matchPatches = await _measurements.LoadMatchPatchesAsync(queueId, ct);

        // The union: a patch whose matches landed but whose folds have not run is the state this page
        // exists to name, and it has no scope row.
        var coveredPatches = matchPatches
            .Concat(scopeVersions)
            .Where(version => PatchVersion.TryParse(version, out _))
            .Select(PatchVersion.Normalize)
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(PatchVersion.Parse)
            .Take(patchCount)
            .ToList();

        if (coveredPatches.Count == 0)
        {
            return new PatchCoverageReadModel
            {
                QueueId = queueId,
                MinSampleGames = floor,
                FloorNote = PatchCoverageRows.FloorNote(floor),
                Verdict = PatchVerdict.Unknown,
                Status = DetectorStatus.Unknown,
                Headline = "No match and no aggregate row carries a usable patch, so there is nothing to judge.",
                SourceNote = PatchCoverageRows.SourceNote,
                EvaluatedAtUtc = now
            };
        }

        var patchArray = coveredPatches.ToArray();

        var expectedParticipants = QueueDataQualityProfile.ForQueue(queueId).ExpectedParticipants;
        var ingestion = await measurements.TryAsync(
            "Patch-coverage measurement ingestion",
            () => _measurements.LoadIngestionAsync(queueId, patchArray, expectedParticipants, ct), ct);
        var coverage = await measurements.TryAsync(
            "Patch-coverage measurement coverage",
            () => _measurements.LoadCoverageAsync(queueId, coveredPatches, scopeVersionsByPatch, floor, settings, ct), ct);
        var served = await measurements.TryAsync(
            "Patch-coverage served patch",
            () => summaries.GetServedPatchAsync(ct), ct);

        // Normalised like every row key: the directory resolves on the stored GameVersion.
        var currentPatch = PatchVersion.TryParse(served.Value, out _)
            ? PatchVersion.Normalize(served.Value)
            : served.Value;

        // These are the page's question: without ingestion an unaggregated patch looks empty, without
        // coverage a thin patch looks unaggregated, without the served patch no verdict has a subject, so
        // a failure must read "not measured".
        if (!ingestion.IsMeasured || !coverage.IsMeasured || !served.IsMeasured)
        {
            return new PatchCoverageReadModel
            {
                QueueId = queueId,
                MinSampleGames = floor,
                FloorNote = PatchCoverageRows.FloorNote(floor),
                CurrentPatch = currentPatch,
                Verdict = PatchVerdict.Unknown,
                Status = DetectorStatus.Unknown,
                Headline = "Patch coverage could not be measured, so no patch has a verdict.",
                UnknownReason = ingestion.UnknownReason ?? coverage.UnknownReason ?? served.UnknownReason,
                SourceNote = PatchCoverageRows.SourceNote,
                EvaluatedAtUtc = now
            };
        }

        var folds = await _folds.LoadAsync(coverage.Value!, ct);

        // The bar comes from the patches strictly older than the one served: the served patch and newer
        // are still filling, and a filling patch in its own reference drags the bar down until an empty
        // patch reads green.
        var settled = coveredPatches
            .Where(patch => currentPatch is null
                || (PatchVersion.TryParse(patch, out var candidate)
                    && PatchVersion.TryParse(currentPatch, out var served)
                    && candidate < served))
            .Select(patch => coverage.Value!.GetValueOrDefault(patch))
            .Where(value => value is { Lines: > 0 })
            .Select(value => value!.LinesPastFloor)
            .ToList();

        var bar = PatchCoverageEvaluator.ReadBar(
            settled,
            settings.ServableLinesRatio,
            settings.ServableLinesMinimum,
            currentPatch);

        var rows = coveredPatches
            .Select(patch => PatchCoverageRows.BuildPatchRow(
                patch,
                patch == currentPatch,
                ingestion.Value!.GetValueOrDefault(patch),
                coverage.Value!.GetValueOrDefault(patch),
                folds,
                bar,
                floor,
                detectorOptions.Value,
                now))
            .ToList();

        var current = rows.FirstOrDefault(row => row.IsCurrent);

        return new PatchCoverageReadModel
        {
            QueueId = queueId,
            MinSampleGames = floor,
            FloorNote = PatchCoverageRows.FloorNote(floor),
            CurrentPatch = currentPatch,
            Verdict = current?.Verdict ?? PatchVerdict.Unknown,
            Status = current?.Status ?? DetectorStatus.Unknown,
            Headline = PatchCoverageRows.BuildHeadline(rows, championsListOptions.Value.MinServablePatchLines),
            Patches = rows,
            ParticipantsNote = PatchCoverageRows.ParticipantsNote(expectedParticipants),
            SourceNote = PatchCoverageRows.SourceNote,
            EvaluatedAtUtc = now
        };
    }
}
