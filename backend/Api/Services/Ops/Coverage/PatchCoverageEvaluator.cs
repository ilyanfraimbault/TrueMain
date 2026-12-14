using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.DataQuality;

namespace TrueMain.Services.Ops.Coverage;

/// <summary>
/// The judgement half of the patch-coverage view: turns measured counts into "is this patch
/// servable", with no database and no clock, so the bar is testable without a Postgres container
/// (as for <see cref="DataQualityDetectorEvaluator"/>).
/// </summary>
internal static class PatchCoverageEvaluator
{
    /// <summary>
    /// The bar a patch's past-the-floor line count must reach, and the sentence saying where it came
    /// from.
    /// </summary>
    /// <remarks>
    /// A ratio of the settled patches' median rather than an absolute count: lines clearing the floor
    /// grow with the tracked population, so a fixed count would go permanently green on a large
    /// database and red on a small one. With no reference the configured minimum applies, crude but an
    /// answer.
    /// </remarks>
    public static PatchCoverageBar ReadBar(
        IReadOnlyList<long> settledLinesPastFloor,
        double ratio,
        long minimum,
        string? servedPatch)
    {
        ArgumentNullException.ThrowIfNull(settledLinesPastFloor);

        var median = Median(settledLinesPastFloor);
        if (median is not { } reference)
        {
            return new PatchCoverageBar(
                minimum,
                $"No settled patch to compare against, so the configured floor of {minimum} lines applies instead.",
                Reference: null,
                ReferencePatches: 0);
        }

        var patchLabel = servedPatch is null ? "the patch being served" : servedPatch;

        return new PatchCoverageBar(
            reference * Math.Max(0, ratio),
            $"{ratio:P0} of the {reference:F0}-line median across the {settledLinesPastFloor.Count} settled patch(es) older than {patchLabel}.",
            reference,
            settledLinesPastFloor.Count);
    }

    /// <summary>
    /// The verdict for one patch, first match wins. "Nothing aggregated this yet" and "aggregated and
    /// genuinely short" cause the same low number and call for opposite reactions, so they are never
    /// collapsed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <paramref name="aggregateRows"/> answers whether the fold ran, counting the lane-less sentinel
    /// rows; <paramref name="lines"/> answers whether the patch is rankable. Deciding "not aggregated"
    /// from the lines would mislabel a patch whose rows carry no lane.
    /// </para>
    /// <para>
    /// Severity depends on whether the patch is served: a thin patch nobody reads is history, a thin
    /// patch behind today's tier list is red.
    /// </para>
    /// </remarks>
    public static PatchCoverageVerdict ReadVerdict(
        long matches,
        long aggregateRows,
        long lines,
        long linesPastFloor,
        double bar,
        bool isServed)
        => (matches, aggregateRows) switch
        {
            (<= 0, <= 0) => new PatchCoverageVerdict(PatchVerdict.Unknown, DetectorStatus.Unknown, Judged: false),
            (_, <= 0) => new PatchCoverageVerdict(PatchVerdict.NotAggregated, DetectorStatus.Amber, Judged: false),
            // The fold ran, but nothing it produced can carry a patch-scoped page: thin, not unaggregated.
            _ when lines <= 0 => new PatchCoverageVerdict(PatchVerdict.Thin, isServed ? DetectorStatus.Red : DetectorStatus.Amber, Judged: true),
            _ when linesPastFloor >= bar => new PatchCoverageVerdict(PatchVerdict.Servable, DetectorStatus.Green, Judged: true),
            _ => new PatchCoverageVerdict(PatchVerdict.Thin, isServed ? DetectorStatus.Red : DetectorStatus.Amber, Judged: true)
        };

    /// <summary>
    /// Middle value, averaging the two middles on an even count. Null on an empty set: 0 would be a
    /// bar every patch clears, an empty one included.
    /// </summary>
    public static double? Median(IReadOnlyList<long> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Count == 0)
        {
            return null;
        }

        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;

        return sorted.Count % 2 == 1
            ? sorted[middle]
            : (sorted[middle - 1] + sorted[middle]) / 2d;
    }
}

/// <summary>The servable bar and the sentence that says where it came from.</summary>
/// <param name="Value">Lines past the floor a patch must reach.</param>
/// <param name="Note">Provenance in words: a bar without it is not an answer.</param>
/// <param name="Reference">The median it was derived from, or null when the fallback applied.</param>
/// <param name="ReferencePatches">How many settled patches fed that median.</param>
internal sealed record PatchCoverageBar(double Value, string Note, double? Reference, int ReferencePatches);

/// <summary>One patch's verdict, its badge colour, and whether it was judged against the bar at all.</summary>
internal sealed record PatchCoverageVerdict(PatchVerdict Verdict, DetectorStatus Status, bool Judged);
