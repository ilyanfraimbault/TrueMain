using System.Globalization;
using Core.Lol.Patches;
using TrueMain.Options;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.DataQuality;

namespace TrueMain.Services.Ops.Coverage;

/// <summary>
/// The assembly half of the patch-coverage view: turns the measured counts and the
/// <see cref="PatchCoverageEvaluator"/> verdicts into read-model rows and operator sentences, with
/// no database and no clock of its own.
/// </summary>
internal static class PatchCoverageRows
{
    public const string SourceNote =
        "Ingestion is grouped over `matches` on its stored patch column for the covered patches — "
        + "`match_participants` is not read; coverage groups `champion_aggregate_scopes` on the same "
        + "(champion, lane) grain, queue filter and games floor the champion directory reads with; each fold is one "
        + "grouped rollup of its own table. None of the fold tables is indexed on its patch column, so this is a set "
        + "of grouped scans — affordable behind an explicit navigation, which is why it is its own page rather than "
        + "a card on the overview, and served from a cache a few minutes old at most.";

    /// <summary>
    /// How the participant figures are obtained: derived, not counted. Counting them means grouping the
    /// largest table per (patch, day), which exceeds the statement timeout.
    /// </summary>
    public static string ParticipantsNote(int expectedParticipants)
        => expectedParticipants > 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Participants are derived, not counted: {expectedParticipants} per match, the full roster of this queue, times the match count. A stored match missing part of its roster is the wrongParticipantCount data-quality check's to name.")
            : "Participants are not derived for this queue: it has no known roster size, so every participant figure reads 0.";

    public static PatchCoverageRowReadModel BuildPatchRow(
        string patch,
        bool isCurrent,
        PatchIngestion? ingestion,
        PatchCoverage? coverage,
        IReadOnlyList<FoldMeasurement> folds,
        PatchCoverageBar bar,
        int floor,
        DataQualityDetectorOptions detectorSettings,
        DateTime now)
    {
        var matches = ingestion?.Matches ?? 0;
        var lines = coverage?.Lines ?? 0;
        var linesPastFloor = coverage?.LinesPastFloor ?? 0;
        // Every scope row on the patch, lane-less sentinels included. "Has the fold run"
        // and "is the patch rankable" are different questions and need different counts.
        var aggregateRows = coverage?.BuildRows ?? 0;

        var verdict = PatchCoverageEvaluator.ReadVerdict(
            matches, aggregateRows, lines, linesPastFloor, bar.Value, isCurrent);

        // Worded from the verdict, never computed from the count alone: a sentence that
        // says "142 lines clear the floor" beside an amber badge leaves the reader to
        // guess which of the two low-coverage causes they are looking at.
        var headline = verdict.Verdict switch
        {
            PatchVerdict.Unknown => "No match and no aggregate row on this patch — nothing to judge.",
            PatchVerdict.NotAggregated => string.Create(
                CultureInfo.InvariantCulture,
                $"{matches} match(es) ingested and not one aggregate row yet — the folds have not reached this patch. Not thin: unaggregated."),
            PatchVerdict.Servable => string.Create(
                CultureInfo.InvariantCulture,
                $"{linesPastFloor} of {lines} (champion, lane) lines clear the {floor}-game floor, at or above the bar of {bar.Value:F0} — enough for the directory and tier list to rank on."),
            // Aggregated, and still with nothing to rank. Worth its own sentence: the
            // generic thin wording would print "0 of 0 lines", which reads as a bug.
            PatchVerdict.Thin when lines <= 0 => string.Create(
                CultureInfo.InvariantCulture,
                $"{aggregateRows} aggregate row(s) on this patch and not one carries a lane, so the directory and tier list have nothing to rank. Aggregated, not rankable."),
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $"Only {linesPastFloor} of {lines} (champion, lane) lines clear the {floor}-game floor, against a bar of {bar.Value:F0}{(isCurrent ? " — and this is the patch the site serves, so the tier list is ranking on those lines" : string.Empty)}.")
        };

        return new PatchCoverageRowReadModel
        {
            Patch = patch,
            IsCurrent = isCurrent,
            Verdict = verdict.Verdict,
            Status = verdict.Status,
            Headline = headline,
            Matches = matches,
            Participants = ingestion?.Participants ?? 0,
            FirstGameStartUtc = ingestion?.FirstGameStartUtc,
            LastGameStartUtc = ingestion?.LastGameStartUtc,
            Daily = ingestion?.Daily ?? [],
            Lines = lines,
            LinesPastFloor = linesPastFloor,
            Champions = coverage?.Champions ?? 0,
            ChampionsPastFloor = coverage?.ChampionsPastFloor ?? 0,
            ServableLinesBar = verdict.Judged ? bar.Value : null,
            ServableLinesBarNote = verdict.Judged ? bar.Note : null,
            BelowFloorCount = coverage?.BelowFloorCount ?? 0,
            BelowFloor = coverage?.BelowFloor ?? [],
            Folds = [.. folds.Select(fold => BuildFoldRow(fold, patch, ingestion, detectorSettings, now))]
        };
    }

    private static PatchFoldCoverageReadModel BuildFoldRow(
        FoldMeasurement fold,
        string patch,
        PatchIngestion? ingestion,
        DataQualityDetectorOptions settings,
        DateTime now)
    {
        var pending = fold.Spec.Pending?.Invoke(ingestion);

        if (fold.UnknownReason is not null)
        {
            return new PatchFoldCoverageReadModel
            {
                Key = fold.Spec.Key,
                Label = fold.Spec.Label,
                Status = DetectorStatus.Unknown,
                PendingMatches = pending,
                Note = "This fold could not be measured: " + fold.UnknownReason
            };
        }

        // A fold that shipped mid-corpus has no rows before it existed and never will:
        // raw match payloads are not kept, so there is nothing to backfill from. Reporting
        // that as 0 would read as "the fold is broken on this patch", which is the one
        // thing it is not.
        if (fold.FirstMeasuredPatch is { } first
            && PatchVersion.TryParse(patch, out var parsed)
            && PatchVersion.TryParse(first, out var parsedFirst)
            && parsed < parsedFirst)
        {
            return new PatchFoldCoverageReadModel
            {
                Key = fold.Spec.Key,
                Label = fold.Spec.Label,
                Measured = false,
                FirstMeasuredPatch = first,
                NotMeasuredNote = $"Not measured before {first} — the fold shipped mid-corpus and raw matches are not kept, so this patch can never be backfilled.",
                Status = DetectorStatus.Unknown,
                PendingMatches = pending,
                Note = fold.Spec.Note
            };
        }

        var row = fold.ByPatch.GetValueOrDefault(patch);
        var age = DataQualityDetectorEvaluator.AgeHours(row?.LastAggregatedAtUtc, now);

        return new PatchFoldCoverageReadModel
        {
            Key = fold.Spec.Key,
            Label = fold.Spec.Label,
            FirstMeasuredPatch = fold.FirstMeasuredPatch,
            Rows = row?.Rows ?? 0,
            Champions = row?.Champions ?? 0,
            LastAggregatedAtUtc = row?.LastAggregatedAtUtc,
            AgeHours = age,
            Status = DataQualityDetectorEvaluator
                .Classify(age, settings.AggregationStaleAmberHours, settings.AggregationStaleRedHours)
                ,
            PendingMatches = pending,
            Note = fold.Spec.Note
        };
    }

    /// <summary>
    /// The current patch's headline, followed by why the site is not on any newer patch yet.
    /// </summary>
    /// <param name="rows">Every covered patch's row, newest first.</param>
    /// <param name="minServableLines">The bar the directory switches patch on, <c>ChampionsList:MinServablePatchLines</c>.</param>
    public static string BuildHeadline(IReadOnlyList<PatchCoverageRowReadModel> rows, int minServableLines)
    {
        var current = rows.FirstOrDefault(row => row.IsCurrent);
        if (current is null)
        {
            return "Nothing has been aggregated on any covered patch, so no patch is servable.";
        }

        // The newest ingested patch, the newest aggregated one and the patch the site serves are three
        // different things, and the gaps between them are invisible on every public page.
        var newer = rows.TakeWhile(row => !row.IsCurrent).ToList();
        var newestIngested = newer.FirstOrDefault();
        var waiting = newestIngested is { Verdict: PatchVerdict.NotAggregated }
            ? string.Create(
                CultureInfo.InvariantCulture,
                $" Patch {newestIngested.Patch} has {newestIngested.Matches} ingested match(es) and no aggregate row, so the site is still serving {current.Patch}.")
            : string.Empty;

        var declined = newer.FirstOrDefault(row => row.Verdict is not (PatchVerdict.NotAggregated or PatchVerdict.Unknown));
        var notServed = declined switch
        {
            null => string.Empty,
            _ when declined.LinesPastFloor < minServableLines => string.Create(
                CultureInfo.InvariantCulture,
                $" Patch {declined.Patch} is aggregated, but only {declined.LinesPastFloor} of its lines clear the floor, short of the {minServableLines} the directory needs to switch (ChampionsList:MinServablePatchLines), so the site is still serving {current.Patch}."),
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" Patch {declined.Patch} is aggregated, and the directory still resolves to {current.Patch}.")
        };

        return current.Headline + waiting + notServed;
    }

    public static string FloorNote(int floor)
        => floor <= 0
            ? "No games floor is configured (ChampionsList:MinSampleGames is 0), so every line with a single game is served."
            : string.Create(
                CultureInfo.InvariantCulture,
                $"A (champion, lane) line needs at least {floor} games on a patch before the champion directory lists it and the tier list ranks it — ChampionsList:MinSampleGames. Lines below it are dropped from the payload entirely, so a thin patch reads as a short list rather than as an error.");
}
