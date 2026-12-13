using System.Globalization;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Database;

namespace TrueMain.Services.Ops.DataQuality;

/// <summary>
/// The judgement half of the data-quality detectors: turns a measured number into a
/// green/amber/red verdict, with no database and no clock, so the thresholds (the part that gets
/// argued about) are testable without a Postgres container, as for
/// <see cref="StorageForecastCalculator"/>.
/// </summary>
internal static class DataQualityDetectorEvaluator
{
    /// <summary>
    /// Classifies a "more is worse" measurement (a count, a ratio, an age in hours) against its amber
    /// and red levels.
    /// </summary>
    /// <remarks>
    /// Reaching a level is <c>&gt;=</c>: a threshold of 1 duplicate group must fire on the first one.
    /// A level of <c>0</c> or less is disabled, which is how a warning-only signal is configured. A
    /// <see langword="null"/> measurement is <see cref="DetectorStatus.Unknown"/>, never green: "could
    /// not measure" and "measured and fine" are different answers.
    /// </remarks>
    public static DetectorStatus Classify(double? value, double amberAt, double redAt)
    {
        if (value is null || double.IsNaN(value.Value))
        {
            return DetectorStatus.Unknown;
        }

        if (redAt > 0 && value.Value >= redAt)
        {
            return DetectorStatus.Red;
        }

        return amberAt > 0 && value.Value >= amberAt ? DetectorStatus.Amber : DetectorStatus.Green;
    }

    /// <inheritdoc cref="Classify(double?, double, double)"/>
    public static DetectorStatus Classify(long? value, long amberAt, long redAt)
        => Classify(value is null ? null : (double)value.Value, amberAt, redAt);

    /// <summary>
    /// Rolls row verdicts into the card's, with precedence <c>Red &gt; Amber &gt; Unknown &gt; Green</c>.
    /// </summary>
    /// <remarks>
    /// Unknown above red would let one unmeasurable platform hide a real failure on another; below
    /// green would let a card claim to be clean while part of it was never measured.
    /// </remarks>
    public static DetectorStatus Worst(IEnumerable<DetectorStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);

        var sawUnknown = false;
        var sawAmber = false;
        var sawAny = false;

        foreach (var status in statuses)
        {
            sawAny = true;
            switch (status)
            {
                case DetectorStatus.Red:
                    return DetectorStatus.Red;
                case DetectorStatus.Amber:
                    sawAmber = true;
                    break;
                case DetectorStatus.Unknown:
                    sawUnknown = true;
                    break;
                case DetectorStatus.Green:
                default:
                    break;
            }
        }

        if (sawAmber)
        {
            return DetectorStatus.Amber;
        }

        // No rows at all is not a pass either: the detector produced nothing to judge.
        return sawUnknown || !sawAny ? DetectorStatus.Unknown : DetectorStatus.Green;
    }

    /// <summary>
    /// <paramref name="part"/> as a percentage of <paramref name="total"/>, or <see langword="null"/>
    /// for an empty sample: 0 would read as "perfectly clean".
    /// </summary>
    public static double? Percent(long part, long total)
        => total <= 0 ? null : part * 100d / total;

    /// <summary>
    /// Hours between <paramref name="sinceUtc"/> and <paramref name="nowUtc"/>, or
    /// <see langword="null"/> when the timestamp is absent. Clock skew into the future reads as zero,
    /// not as a negative age.
    /// </summary>
    public static double? AgeHours(DateTime? sinceUtc, DateTime nowUtc)
        => sinceUtc is null ? null : Math.Max(0, (nowUtc - sinceUtc.Value).TotalHours);

    /// <summary>
    /// The orphan-share level in the newer half of a two-window sample, and how far it moved from
    /// the older half.
    /// </summary>
    /// <remarks>
    /// With one half empty the level is still reported but the rise is <see langword="null"/>: a
    /// trend against nothing would show a full-scale jump or drop.
    /// </remarks>
    public static OrphanRatioReading ReadOrphanRatio(
        long recentOrphans,
        long recentParticipants,
        long previousOrphans,
        long previousParticipants)
    {
        var recentPercent = Percent(recentOrphans, recentParticipants);
        var previousPercent = Percent(previousOrphans, previousParticipants);

        // Prefer the newer half, the state of ingestion now; fall back to the whole sample when it is
        // empty (a platform whose newest matches all predate the split still has a share to report).
        var level = recentPercent ?? Percent(
            recentOrphans + previousOrphans,
            recentParticipants + previousParticipants);

        var risePoints = recentPercent is not null && previousPercent is not null
            ? recentPercent.Value - previousPercent.Value
            : (double?)null;

        return new OrphanRatioReading(level, previousPercent, risePoints);
    }

    /// <summary>
    /// The trend's vote on one orphan row.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rise is an early warning for a share sliding towards 100%, so it only votes once the
    /// level clears <paramref name="minLevelPercent"/>: below that, a move is inside the sampling
    /// noise, and colouring the card for it is how a detector gets ignored.
    /// </para>
    /// <para>
    /// A reading with no trend does not vote either. Both return <see cref="DetectorStatus.Green"/>,
    /// not <see cref="DetectorStatus.Unknown"/>: the level was measured, and an abstaining trend must
    /// not drag the card to "not measured".
    /// </para>
    /// </remarks>
    public static DetectorStatus ClassifyOrphanRise(
        OrphanRatioReading reading,
        double minLevelPercent,
        double amberAt,
        double redAt)
    {
        ArgumentNullException.ThrowIfNull(reading);

        if (reading.RisePoints is null || reading.Percent is null || reading.Percent.Value < minLevelPercent)
        {
            return DetectorStatus.Green;
        }

        return Classify(reading.RisePoints, amberAt, redAt);
    }

    /// <summary>
    /// Flags patches whose match count is abnormally thin against the median of the comparable ones.
    /// </summary>
    /// <remarks>
    /// The first and last patches are never judged: the newest is still filling and the oldest is
    /// being trimmed by retention, so judging them would flag a healthy pipeline every day. They are
    /// still returned, marked unjudged, so the operator sees the whole distribution.
    /// </remarks>
    /// <param name="patchesOldestFirst">
    /// One entry per patch, oldest first. The caller orders them: only it knows how to compare patch
    /// strings.
    /// </param>
    /// <param name="thinRatio">Fraction of the median below which a patch is flagged.</param>
    /// <param name="minComparablePatches">
    /// Comparable (judged) patches required before any verdict is given at all.
    /// </param>
    public static PatchVolumeReading ReadPatchVolumes(
        IReadOnlyList<PatchVolume> patchesOldestFirst,
        double thinRatio,
        int minComparablePatches)
    {
        ArgumentNullException.ThrowIfNull(patchesOldestFirst);

        // Everything but the two edges; with two patches or fewer the set is empty, the unknown case.
        var judgedIndices = Enumerable
            .Range(0, patchesOldestFirst.Count)
            .Where(index => index > 0 && index < patchesOldestFirst.Count - 1)
            .ToList();

        if (judgedIndices.Count < Math.Max(1, minComparablePatches))
        {
            return new PatchVolumeReading(
                null,
                [.. patchesOldestFirst.Select(patch => new PatchVolumeVerdict(patch, false, false))],
                judgedIndices.Count);
        }

        var median = Median([.. judgedIndices.Select(index => (double)patchesOldestFirst[index].Matches)]);
        var floor = median * thinRatio;

        var verdicts = new List<PatchVolumeVerdict>(patchesOldestFirst.Count);
        for (var index = 0; index < patchesOldestFirst.Count; index++)
        {
            var judged = judgedIndices.Contains(index);
            verdicts.Add(new PatchVolumeVerdict(
                patchesOldestFirst[index],
                judged,
                judged && patchesOldestFirst[index].Matches < floor));
        }

        return new PatchVolumeReading(median, verdicts, judgedIndices.Count);
    }

    /// <summary>Formats an age in hours the way every detector row says it.</summary>
    public static string? FormatAge(double? hours)
    {
        if (hours is null)
        {
            return null;
        }

        return hours.Value switch
        {
            < 1 => string.Create(CultureInfo.InvariantCulture, $"{hours.Value * 60:F0} min ago"),
            < 48 => string.Create(CultureInfo.InvariantCulture, $"{hours.Value:F1} h ago"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{hours.Value / 24:F1} d ago")
        };
    }

    private static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;

        // Spelled out rather than taken from a helper: the integer division is where a median goes
        // subtly wrong.
        return sorted.Count % 2 == 1
            ? sorted[middle]
            : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}


/// <summary>
/// The orphan share now, in the previous window, and the movement between them, in percent and
/// points; null when the underlying window was empty.
/// </summary>
internal sealed record OrphanRatioReading(double? Percent, double? PreviousPercent, double? RisePoints);

/// <summary>One patch's ingested match count.</summary>
internal sealed record PatchVolume(string Patch, long Matches);

/// <summary>A patch's volume verdict: whether it was judged at all, and whether it is thin.</summary>
internal sealed record PatchVolumeVerdict(PatchVolume Patch, bool Judged, bool Thin);

/// <summary>
/// The patch-volume reading. <paramref name="MedianMatches"/> is null when there were too
/// few comparable patches to compute one, in which case no verdict is a pass.
/// </summary>
internal sealed record PatchVolumeReading(
    double? MedianMatches,
    IReadOnlyList<PatchVolumeVerdict> Verdicts,
    int ComparablePatches);
